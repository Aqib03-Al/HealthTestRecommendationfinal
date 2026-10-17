"""
Train Decision Tree, Naive Bayes, and Random Forest for severity + tests.

Select best severity model and best tests model SEPARATELY.
Tune test probability threshold on a train-only validation split.
"""

from __future__ import annotations

import json
from pathlib import Path

import joblib
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd
from sklearn.base import clone
from sklearn.ensemble import RandomForestClassifier
from sklearn.metrics import (
    accuracy_score,
    confusion_matrix,
    f1_score,
    hamming_loss,
    precision_score,
    recall_score,
)
from sklearn.model_selection import GroupKFold, GroupShuffleSplit
from sklearn.multioutput import MultiOutputClassifier
from sklearn.naive_bayes import BernoulliNB, GaussianNB
from sklearn.tree import DecisionTreeClassifier

from src.config import (
    FEATURE_LIST_PATH,
    MODELS_DIR,
    RANDOM_STATE,
    REPORTS_DIR,
    TEST_LIST_PATH,
    TEST_THRESHOLD_CANDIDATES,
    TRAINING_DATA_CSV,
)

MODEL_VERSION = "v2"
SEVERITY_LABELS = ["Mild", "Moderate", "Severe"]


def _load_feature_and_test_lists() -> tuple[list[str], list[str]]:
    feature_list = json.loads(FEATURE_LIST_PATH.read_text(encoding="utf-8"))
    test_list = json.loads(TEST_LIST_PATH.read_text(encoding="utf-8"))
    return feature_list, test_list


def _encode_gender_if_text(
    data: pd.DataFrame, feature_list: list[str]
) -> tuple[pd.DataFrame, list[str]]:
    """If gender is text, replace with is_female (0/1) and update feature_list.json."""
    if "gender" not in data.columns:
        return data, feature_list

    gender_series = data["gender"]
    is_text = (
        gender_series.dtype == object
        or str(gender_series.dtype).startswith("string")
        or pd.api.types.is_string_dtype(gender_series)
    )
    if not is_text:
        return data, feature_list

    data = data.copy()
    normalised = gender_series.astype(str).str.strip().str.lower()
    data["is_female"] = (normalised == "female").astype(int)
    data = data.drop(columns=["gender"])

    feature_list = [
        "is_female" if name == "gender" else name for name in feature_list
    ]
    if "is_female" not in feature_list and "gender" not in feature_list:
        feature_list.append("is_female")

    FEATURE_LIST_PATH.write_text(
        json.dumps(feature_list, indent=2), encoding="utf-8"
    )
    print("Encoded text gender -> is_female (0/1); updated feature_list.json")
    return data, feature_list


def _make_model_pair(model_name: str) -> tuple[object, object]:
    """
    Return (severity_model, tests_model).
    class_weight='balanced' ONLY on severity for DT/RF. Tests models unweighted.
    """
    if model_name == "DecisionTree":
        severity = DecisionTreeClassifier(
            max_depth=12,
            min_samples_leaf=3,
            class_weight="balanced",
            random_state=RANDOM_STATE,
        )
        tests = DecisionTreeClassifier(
            max_depth=12,
            min_samples_leaf=3,
            random_state=RANDOM_STATE,
        )
    elif model_name == "NaiveBayes":
        severity = GaussianNB()
        tests = MultiOutputClassifier(BernoulliNB())
    elif model_name == "RandomForest":
        severity = RandomForestClassifier(
            n_estimators=200,
            min_samples_leaf=2,
            class_weight="balanced",
            random_state=RANDOM_STATE,
            n_jobs=-1,
        )
        tests = RandomForestClassifier(
            n_estimators=200,
            min_samples_leaf=2,
            random_state=RANDOM_STATE,
            n_jobs=-1,
        )
    else:
        raise ValueError(f"Unknown model: {model_name}")
    return severity, tests


def _positive_proba_matrix(tests_model, x_data: np.ndarray) -> np.ndarray:
    """Return (n_samples, n_tests) positive-class probabilities."""
    if not hasattr(tests_model, "predict_proba"):
        return np.asarray(tests_model.predict(x_data), dtype=float)

    proba_output = tests_model.predict_proba(x_data)
    if isinstance(proba_output, list):
        columns: list[np.ndarray] = []
        for class_proba in proba_output:
            if class_proba.shape[1] == 1:
                columns.append(class_proba[:, 0])
            else:
                columns.append(class_proba[:, -1])
        return np.column_stack(columns)

    return np.asarray(proba_output, dtype=float)


def _severity_holdout_metrics(
    severity_model, x_train, y_train, x_test, y_test
) -> dict[str, float]:
    train_pred = severity_model.predict(x_train)
    test_pred = severity_model.predict(x_test)
    return {
        "train_accuracy": float(accuracy_score(y_train, train_pred)),
        "test_accuracy": float(accuracy_score(y_test, test_pred)),
        "macro_precision": float(
            precision_score(y_test, test_pred, average="macro", zero_division=0)
        ),
        "macro_recall": float(
            recall_score(y_test, test_pred, average="macro", zero_division=0)
        ),
        "macro_f1": float(
            f1_score(y_test, test_pred, average="macro", zero_division=0)
        ),
    }


def _severity_group_cv_macro_f1(
    severity_model, x_all: np.ndarray, y_all: np.ndarray, groups: np.ndarray
) -> tuple[float, float]:
    """5-fold GroupKFold macro F1 -> (mean, std)."""
    group_kfold = GroupKFold(n_splits=5)
    fold_scores: list[float] = []
    for train_idx, test_idx in group_kfold.split(x_all, y_all, groups):
        fold_model = clone(severity_model)
        fold_model.fit(x_all[train_idx], y_all[train_idx])
        fold_pred = fold_model.predict(x_all[test_idx])
        fold_scores.append(
            float(
                f1_score(
                    y_all[test_idx],
                    fold_pred,
                    average="macro",
                    zero_division=0,
                )
            )
        )
    return float(np.mean(fold_scores)), float(np.std(fold_scores))


def _tests_metrics_from_pred(
    y_true: np.ndarray, y_pred: np.ndarray
) -> dict[str, float | int]:
    """micro/macro F1, Hamming, subset + macro F1 on labels with >=1 positive."""
    macro_all = float(
        f1_score(y_true, y_pred, average="macro", zero_division=0)
    )
    positive_mask = y_true.sum(axis=0) >= 1
    n_zero = int((~positive_mask).sum())
    n_active = int(positive_mask.sum())
    if n_active > 0:
        macro_active = float(
            f1_score(
                y_true[:, positive_mask],
                y_pred[:, positive_mask],
                average="macro",
                zero_division=0,
            )
        )
    else:
        macro_active = 0.0

    return {
        "micro_f1": float(
            f1_score(y_true, y_pred, average="micro", zero_division=0)
        ),
        "macro_f1": macro_all,
        "macro_f1_active_labels": macro_active,
        "n_tests_zero_positives_in_eval": n_zero,
        "n_tests_with_positives_in_eval": n_active,
        "hamming_loss": float(hamming_loss(y_true, y_pred)),
        "subset_accuracy": float(accuracy_score(y_true, y_pred)),
    }


def _tests_holdout_metrics(tests_model, x_test, y_test) -> dict[str, float | int]:
    test_pred = tests_model.predict(x_test)
    return _tests_metrics_from_pred(y_test, np.asarray(test_pred))


def _tune_test_threshold(
    tests_model_template,
    x_train: np.ndarray,
    y_train: np.ndarray,
    groups_train: np.ndarray,
) -> tuple[float, dict[str, float]]:
    """
    Split TRAIN further with GroupShuffleSplit; pick threshold by val micro F1.
    Never touches the held-out test set.
    """
    splitter = GroupShuffleSplit(
        n_splits=1, test_size=0.2, random_state=RANDOM_STATE
    )
    fit_idx, val_idx = next(splitter.split(x_train, y_train, groups_train))

    fit_groups = set(groups_train[fit_idx])
    val_groups = set(groups_train[val_idx])
    overlap = fit_groups & val_groups
    print(
        f"  threshold tune split: fit={len(fit_idx)} val={len(val_idx)}  "
        f"base_id overlap={len(overlap)} (expect 0)"
    )
    if overlap:
        raise RuntimeError("base_id leak in threshold validation split")

    model = clone(tests_model_template)
    model.fit(x_train[fit_idx], y_train[fit_idx])
    val_proba = _positive_proba_matrix(model, x_train[val_idx])
    y_val = y_train[val_idx]

    best_threshold = float(TEST_THRESHOLD_CANDIDATES[0])
    best_micro = -1.0
    per_threshold: dict[str, float] = {}

    for threshold in TEST_THRESHOLD_CANDIDATES:
        y_hat = (val_proba >= threshold).astype(int)
        micro = float(
            f1_score(y_val, y_hat, average="micro", zero_division=0)
        )
        per_threshold[str(threshold)] = micro
        print(f"    threshold={threshold:.1f}  val micro F1={micro:.4f}")
        if micro > best_micro:
            best_micro = micro
            best_threshold = float(threshold)

    print(
        f"  chosen threshold={best_threshold}  "
        f"(val micro F1={best_micro:.4f})"
    )
    return best_threshold, per_threshold


def _severe_recall(y_true, y_pred) -> float:
    return float(
        recall_score(
            y_true,
            y_pred,
            labels=["Severe"],
            average="macro",
            zero_division=0,
        )
    )


def _print_comparison_table(
    all_metrics: list[dict],
    best_severity_name: str,
    best_tests_name: str,
    threshold: float,
) -> None:
    headers = [
        "Model",
        "TrainAcc",
        "TestAcc",
        "Sev F1",
        "Sev CV F1",
        "Test microF1",
        "Test macroF1",
        "MacroAct",
    ]
    rows: list[list[str]] = []
    for item in all_metrics:
        sev = item["severity"]
        tst = item["tests"]
        cv_mean = sev["cv_macro_f1_mean"]
        cv_std = sev["cv_macro_f1_std"]
        marker = ""
        if item["model_name"] == best_severity_name:
            marker += " [SEV]"
        if item["model_name"] == best_tests_name:
            marker += " [TESTS]"
        rows.append(
            [
                item["model_name"] + marker,
                f"{sev['train_accuracy']:.3f}",
                f"{sev['test_accuracy']:.3f}",
                f"{sev['macro_f1']:.3f}",
                f"{cv_mean:.3f}+/-{cv_std:.3f}",
                f"{tst['micro_f1']:.3f}",
                f"{tst['macro_f1']:.3f}",
                f"{tst['macro_f1_active_labels']:.3f}",
            ]
        )

    widths = [max(len(h), *(len(r[i]) for r in rows)) for i, h in enumerate(headers)]
    line = "  ".join(h.ljust(widths[i]) for i, h in enumerate(headers))
    print("\n" + "=" * len(line))
    print("MODEL COMPARISON (separate winners per task)")
    print("=" * len(line))
    print(line)
    print("-" * len(line))
    for row in rows:
        print("  ".join(row[i].ljust(widths[i]) for i in range(len(headers))))
    print("=" * len(line))
    print(
        f"Best SEVERITY model: {best_severity_name}  "
        f"(reason: highest severity macro F1 on TEST)"
    )
    print(
        f"Best TESTS model:    {best_tests_name}  "
        f"(reason: highest tests micro F1 on TEST; tie-break macro F1)"
    )
    print(f"Chosen threshold:    {threshold}  (tuned on TRAIN val only)")


def _save_confusion_matrix(
    y_true, y_pred, model_name: str, output_path: Path
) -> None:
    matrix = confusion_matrix(y_true, y_pred, labels=SEVERITY_LABELS)
    fig, ax = plt.subplots(figsize=(6, 5))
    image = ax.imshow(matrix, interpolation="nearest", cmap="Blues")
    fig.colorbar(image, ax=ax)
    ax.set(
        xticks=np.arange(len(SEVERITY_LABELS)),
        yticks=np.arange(len(SEVERITY_LABELS)),
        xticklabels=SEVERITY_LABELS,
        yticklabels=SEVERITY_LABELS,
        xlabel="Predicted",
        ylabel="True",
        title=f"Severity confusion matrix ({model_name})",
    )
    plt.setp(ax.get_xticklabels(), rotation=45, ha="right")
    threshold = matrix.max() / 2.0 if matrix.max() else 0.5
    for row_idx in range(matrix.shape[0]):
        for col_idx in range(matrix.shape[1]):
            ax.text(
                col_idx,
                row_idx,
                str(matrix[row_idx, col_idx]),
                ha="center",
                va="center",
                color="white" if matrix[row_idx, col_idx] > threshold else "black",
            )
    fig.tight_layout()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(output_path, dpi=150)
    plt.close(fig)


def _save_comparison_chart(all_metrics: list[dict], output_path: Path) -> None:
    names = [item["model_name"] for item in all_metrics]
    sev_f1 = [item["severity"]["macro_f1"] for item in all_metrics]
    test_micro = [item["tests"]["micro_f1"] for item in all_metrics]
    test_macro = [item["tests"]["macro_f1"] for item in all_metrics]

    x_pos = np.arange(len(names))
    width = 0.25
    fig, ax = plt.subplots(figsize=(8, 5))
    ax.bar(x_pos - width, sev_f1, width, label="Severity macro F1")
    ax.bar(x_pos, test_micro, width, label="Tests micro F1")
    ax.bar(x_pos + width, test_macro, width, label="Tests macro F1")
    ax.set_xticks(x_pos)
    ax.set_xticklabels(names)
    ax.set_ylim(0, 1.05)
    ax.set_ylabel("Score")
    ax.set_title("Model comparison (per-task selection)")
    ax.legend()
    fig.tight_layout()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(output_path, dpi=150)
    plt.close(fig)


def train_all() -> dict:
    """Train all models, pick per-task winners, tune threshold, save artefacts."""
    print("=" * 60)
    print("TRAIN MODELS (v2 — separate severity / tests winners)")
    print("=" * 60)

    data = pd.read_csv(TRAINING_DATA_CSV)
    feature_list, test_list = _load_feature_and_test_lists()
    data, feature_list = _encode_gender_if_text(data, feature_list)

    missing_features = [name for name in feature_list if name not in data.columns]
    missing_tests = [name for name in test_list if name not in data.columns]
    if missing_features:
        raise ValueError(f"Missing feature columns: {missing_features}")
    if missing_tests:
        raise ValueError(f"Missing test columns: {missing_tests}")
    if "base_id" not in data.columns:
        raise ValueError("training_data.csv must include base_id for group split")
    if "severity" not in data.columns:
        raise ValueError("training_data.csv must include severity target")

    x_all = data[feature_list].to_numpy()
    y_severity = data["severity"].astype(str).to_numpy()
    y_tests = data[test_list].to_numpy()
    groups = data["base_id"].to_numpy()

    splitter = GroupShuffleSplit(
        n_splits=1, test_size=0.2, random_state=RANDOM_STATE
    )
    train_idx, test_idx = next(splitter.split(x_all, y_severity, groups))

    train_groups = set(groups[train_idx])
    test_groups = set(groups[test_idx])
    overlap = train_groups & test_groups
    print(f"Train rows: {len(train_idx)}  |  Test rows: {len(test_idx)}")
    print(f"Train base_ids: {len(train_groups)}  |  Test base_ids: {len(test_groups)}")
    print(f"base_id overlap check: {len(overlap)} overlapping ids (expect 0)")
    if overlap:
        raise RuntimeError(f"base_id leak across split: {sorted(overlap)[:10]}")

    x_train, x_test = x_all[train_idx], x_all[test_idx]
    y_sev_train, y_sev_test = y_severity[train_idx], y_severity[test_idx]
    y_tst_train, y_tst_test = y_tests[train_idx], y_tests[test_idx]
    groups_train = groups[train_idx]

    model_names = ["DecisionTree", "NaiveBayes", "RandomForest"]
    all_metrics: list[dict] = []
    fitted: dict[str, dict] = {}

    MODELS_DIR.mkdir(parents=True, exist_ok=True)
    REPORTS_DIR.mkdir(parents=True, exist_ok=True)

    for model_name in model_names:
        print(f"\n--- Training {model_name} ---")
        severity_model, tests_model = _make_model_pair(model_name)

        severity_model.fit(x_train, y_sev_train)
        tests_model.fit(x_train, y_tst_train)

        sev_metrics = _severity_holdout_metrics(
            severity_model, x_train, y_sev_train, x_test, y_sev_test
        )
        cv_mean, cv_std = _severity_group_cv_macro_f1(
            severity_model, x_all, y_severity, groups
        )
        sev_metrics["cv_macro_f1_mean"] = cv_mean
        sev_metrics["cv_macro_f1_std"] = cv_std
        sev_metrics["cv_macro_f1"] = f"{cv_mean:.4f} +/- {cv_std:.4f}"

        tst_metrics = _tests_holdout_metrics(tests_model, x_test, y_tst_test)

        print(
            f"  severity TRAIN acc={sev_metrics['train_accuracy']:.4f}  "
            f"TEST acc={sev_metrics['test_accuracy']:.4f}  "
            f"gap={sev_metrics['train_accuracy'] - sev_metrics['test_accuracy']:.4f}"
        )
        print(
            f"  severity macro F1={sev_metrics['macro_f1']:.4f}  "
            f"CV F1={sev_metrics['cv_macro_f1']}"
        )
        print(
            f"  tests micro F1={tst_metrics['micro_f1']:.4f}  "
            f"macro F1={tst_metrics['macro_f1']:.4f}  "
            f"macro F1 (active labels)={tst_metrics['macro_f1_active_labels']:.4f}  "
            f"(zero-positive tests in eval: {tst_metrics['n_tests_zero_positives_in_eval']})"
        )
        print(
            f"  hamming={tst_metrics['hamming_loss']:.4f}  "
            f"subset={tst_metrics['subset_accuracy']:.4f}"
        )

        record = {
            "model_name": model_name,
            "severity": sev_metrics,
            "tests": tst_metrics,
        }
        all_metrics.append(record)
        fitted[model_name] = {
            "severity_model": severity_model,
            "tests_model": tests_model,
        }

        model_path = MODELS_DIR / f"{model_name.lower()}.joblib"
        joblib.dump(
            {
                "severity_model": severity_model,
                "tests_model": tests_model,
                "severity_model_name": model_name,
                "tests_model_name": model_name,
                "version": MODEL_VERSION,
                "feature_list": feature_list,
                "test_list": test_list,
            },
            model_path,
        )
        print(f"  saved -> {model_path}")

    # --- Separate winners ---
    best_sev_item = max(all_metrics, key=lambda item: item["severity"]["macro_f1"])
    best_severity_name = best_sev_item["model_name"]

    best_tst_item = max(
        all_metrics,
        key=lambda item: (
            float(item["tests"]["micro_f1"]),
            float(item["tests"]["macro_f1"]),
        ),
    )
    best_tests_name = best_tst_item["model_name"]

    print("\n--- Selection ---")
    print(
        f"Best SEVERITY: {best_severity_name}  "
        f"macro F1={best_sev_item['severity']['macro_f1']:.4f}"
    )
    print(
        f"Best TESTS:    {best_tests_name}  "
        f"micro F1={best_tst_item['tests']['micro_f1']:.4f}  "
        f"macro F1={best_tst_item['tests']['macro_f1']:.4f}"
    )

    print(f"\n--- Threshold tuning on TRAIN only ({best_tests_name}) ---")
    _, tests_template = _make_model_pair(best_tests_name)
    chosen_threshold, threshold_scores = _tune_test_threshold(
        tests_template, x_train, y_tst_train, groups_train
    )

    best_severity_model = fitted[best_severity_name]["severity_model"]
    best_tests_model = fitted[best_tests_name]["tests_model"]

    test_proba = _positive_proba_matrix(best_tests_model, x_test)
    y_tst_pred_thr = (test_proba >= chosen_threshold).astype(int)
    best_tests_at_threshold = _tests_metrics_from_pred(y_tst_test, y_tst_pred_thr)
    print(
        f"  best TESTS model TEST micro F1 @ threshold {chosen_threshold}: "
        f"{best_tests_at_threshold['micro_f1']:.4f}"
    )

    best_sev_pred = best_severity_model.predict(x_test)
    severe_rec = _severe_recall(y_sev_test, best_sev_pred)
    print(f"  best SEVERITY model Severe recall (TEST): {severe_rec:.4f}")

    best_bundle = {
        "severity_model": best_severity_model,
        "severity_model_name": best_severity_name,
        "tests_model": best_tests_model,
        "tests_model_name": best_tests_name,
        "threshold": chosen_threshold,
        "feature_list": feature_list,
        "test_list": test_list,
        "version": MODEL_VERSION,
    }
    best_path = MODELS_DIR / "best_model.joblib"
    joblib.dump(best_bundle, best_path)

    metrics_payload = {
        "version": MODEL_VERSION,
        "selection": {
            "best_severity_model": best_severity_name,
            "best_severity_reason": "highest severity macro F1 on TEST holdout",
            "best_severity_macro_f1": best_sev_item["severity"]["macro_f1"],
            "best_tests_model": best_tests_name,
            "best_tests_reason": (
                "highest tests micro F1 on TEST holdout; tie-break macro F1"
            ),
            "best_tests_micro_f1": best_tst_item["tests"]["micro_f1"],
            "best_tests_macro_f1": best_tst_item["tests"]["macro_f1"],
        },
        "threshold": chosen_threshold,
        "threshold_val_micro_f1": threshold_scores,
        "severe_recall_test": severe_rec,
        "best_tests_at_threshold": best_tests_at_threshold,
        "models": {
            item["model_name"]: {
                "severity": item["severity"],
                "tests": item["tests"],
                "chosen_for_severity": item["model_name"] == best_severity_name,
                "chosen_for_tests": item["model_name"] == best_tests_name,
            }
            for item in all_metrics
        },
    }
    metrics_path = MODELS_DIR / "metrics.json"
    metrics_path.write_text(
        json.dumps(metrics_payload, indent=2), encoding="utf-8"
    )

    cm_path = REPORTS_DIR / "confusion_matrix_best.png"
    _save_confusion_matrix(
        y_sev_test, best_sev_pred, best_severity_name, cm_path
    )

    cmp_path = REPORTS_DIR / "model_comparison.png"
    _save_comparison_chart(all_metrics, cmp_path)

    _print_comparison_table(
        all_metrics, best_severity_name, best_tests_name, chosen_threshold
    )
    print(f"Severe recall (best severity model, TEST): {severe_rec:.4f}")

    print("\n--- Saved ---")
    print(f"Best model   -> {best_path}")
    print(f"Metrics      -> {metrics_path}")
    print(f"Confusion    -> {cm_path}")
    print(f"Comparison   -> {cmp_path}")
    print("\nDone.")
    return metrics_payload


if __name__ == "__main__":
    train_all()
