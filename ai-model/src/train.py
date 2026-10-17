"""
Train Decision Tree, Naive Bayes, and Random Forest for severity + tests.
Pick the best by average of severity macro F1 and tests macro F1.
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
    TRAINING_DATA_CSV,
)

MODEL_VERSION = "v1"
SEVERITY_LABELS = ["Mild", "Moderate", "Severe"]


def _load_feature_and_test_lists() -> tuple[list[str], list[str]]:
    feature_list = json.loads(FEATURE_LIST_PATH.read_text(encoding="utf-8"))
    test_list = json.loads(TEST_LIST_PATH.read_text(encoding="utf-8"))
    return feature_list, test_list


def _encode_gender_if_text(
    data: pd.DataFrame, feature_list: list[str]
) -> tuple[pd.DataFrame, list[str]]:
    """
    If gender is text (Male/Female), replace with is_female (0/1)
    and update feature_list.json. Numeric gender is left unchanged.
    """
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
    """Return (severity_model, tests_model) for a named algorithm."""
    if model_name == "DecisionTree":
        severity = DecisionTreeClassifier(
            max_depth=12, min_samples_leaf=3, random_state=RANDOM_STATE
        )
        tests = DecisionTreeClassifier(
            max_depth=12, min_samples_leaf=3, random_state=RANDOM_STATE
        )
    elif model_name == "NaiveBayes":
        severity = GaussianNB()
        tests = MultiOutputClassifier(BernoulliNB())
    elif model_name == "RandomForest":
        severity = RandomForestClassifier(
            n_estimators=200,
            min_samples_leaf=2,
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


def _tests_holdout_metrics(tests_model, x_test, y_test) -> dict[str, float]:
    test_pred = tests_model.predict(x_test)
    return {
        "micro_f1": float(
            f1_score(y_test, test_pred, average="micro", zero_division=0)
        ),
        "macro_f1": float(
            f1_score(y_test, test_pred, average="macro", zero_division=0)
        ),
        "hamming_loss": float(hamming_loss(y_test, test_pred)),
        "subset_accuracy": float(accuracy_score(y_test, test_pred)),
    }


def _print_comparison_table(all_metrics: list[dict], best_name: str) -> None:
    headers = [
        "Model",
        "Sev Acc",
        "Sev F1",
        "Sev CV F1",
        "Test microF1",
        "Test macroF1",
        "Hamm",
        "Subset",
        "Score",
    ]
    rows: list[list[str]] = []
    for item in all_metrics:
        sev = item["severity"]
        tst = item["tests"]
        cv_mean = sev["cv_macro_f1_mean"]
        cv_std = sev["cv_macro_f1_std"]
        rows.append(
            [
                item["model_name"],
                f"{sev['test_accuracy']:.3f}",
                f"{sev['macro_f1']:.3f}",
                f"{cv_mean:.3f}+/-{cv_std:.3f}",
                f"{tst['micro_f1']:.3f}",
                f"{tst['macro_f1']:.3f}",
                f"{tst['hamming_loss']:.3f}",
                f"{tst['subset_accuracy']:.3f}",
                f"{item['combined_score']:.3f}",
            ]
        )

    widths = [max(len(h), *(len(r[i]) for r in rows)) for i, h in enumerate(headers)]
    line = "  ".join(h.ljust(widths[i]) for i, h in enumerate(headers))
    print("\n" + "=" * len(line))
    print("MODEL COMPARISON")
    print("=" * len(line))
    print(line)
    print("-" * len(line))
    for row in rows:
        print("  ".join(row[i].ljust(widths[i]) for i in range(len(headers))))
    print("=" * len(line))
    print(f"Best model: {best_name}")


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
    test_f1 = [item["tests"]["macro_f1"] for item in all_metrics]
    combined = [item["combined_score"] for item in all_metrics]

    x_pos = np.arange(len(names))
    width = 0.25
    fig, ax = plt.subplots(figsize=(8, 5))
    ax.bar(x_pos - width, sev_f1, width, label="Severity macro F1")
    ax.bar(x_pos, test_f1, width, label="Tests macro F1")
    ax.bar(x_pos + width, combined, width, label="Combined score")
    ax.set_xticks(x_pos)
    ax.set_xticklabels(names)
    ax.set_ylim(0, 1.05)
    ax.set_ylabel("Score")
    ax.set_title("Model comparison")
    ax.legend()
    fig.tight_layout()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(output_path, dpi=150)
    plt.close(fig)


def train_all() -> dict:
    """Train all models, save artefacts, print comparison, return metrics dict."""
    print("=" * 60)
    print("TRAIN MODELS")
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
        combined = (sev_metrics["macro_f1"] + tst_metrics["macro_f1"]) / 2.0

        print(
            f"  severity test acc={sev_metrics['test_accuracy']:.4f}  "
            f"macro F1={sev_metrics['macro_f1']:.4f}  "
            f"CV F1={sev_metrics['cv_macro_f1']}"
        )
        print(
            f"  tests micro F1={tst_metrics['micro_f1']:.4f}  "
            f"macro F1={tst_metrics['macro_f1']:.4f}  "
            f"hamming={tst_metrics['hamming_loss']:.4f}  "
            f"subset={tst_metrics['subset_accuracy']:.4f}"
        )

        record = {
            "model_name": model_name,
            "severity": sev_metrics,
            "tests": tst_metrics,
            "combined_score": float(combined),
        }
        all_metrics.append(record)
        fitted[model_name] = {
            "severity_model": severity_model,
            "tests_model": tests_model,
        }

        # Persist each model pair
        model_path = MODELS_DIR / f"{model_name.lower()}.joblib"
        joblib.dump(
            {
                "severity_model": severity_model,
                "tests_model": tests_model,
                "model_name": model_name,
                "version": MODEL_VERSION,
                "feature_list": feature_list,
                "test_list": test_list,
            },
            model_path,
        )
        print(f"  saved -> {model_path}")

    best = max(all_metrics, key=lambda item: item["combined_score"])
    best_name = best["model_name"]
    best_pair = fitted[best_name]

    best_bundle = {
        "severity_model": best_pair["severity_model"],
        "tests_model": best_pair["tests_model"],
        "model_name": best_name,
        "version": MODEL_VERSION,
        "feature_list": feature_list,
        "test_list": test_list,
    }
    best_path = MODELS_DIR / "best_model.joblib"
    joblib.dump(best_bundle, best_path)

    metrics_payload = {
        "version": MODEL_VERSION,
        "best_model": best_name,
        "models": {
            item["model_name"]: {
                "severity": item["severity"],
                "tests": item["tests"],
                "combined_score": item["combined_score"],
            }
            for item in all_metrics
        },
    }
    metrics_path = MODELS_DIR / "metrics.json"
    metrics_path.write_text(
        json.dumps(metrics_payload, indent=2), encoding="utf-8"
    )

    best_pred = best_pair["severity_model"].predict(x_test)
    cm_path = REPORTS_DIR / "confusion_matrix_best.png"
    _save_confusion_matrix(y_sev_test, best_pred, best_name, cm_path)

    cmp_path = REPORTS_DIR / "model_comparison.png"
    _save_comparison_chart(all_metrics, cmp_path)

    _print_comparison_table(all_metrics, best_name)

    print("\n--- Saved ---")
    print(f"Best model   -> {best_path}")
    print(f"Metrics      -> {metrics_path}")
    print(f"Confusion    -> {cm_path}")
    print(f"Comparison   -> {cmp_path}")
    print("\nDone.")
    return metrics_payload


if __name__ == "__main__":
    train_all()
