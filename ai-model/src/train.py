"""
Train DT / NB / RF with selection on TRAIN cross-validation only.

The held-out TEST set is scored once, at the end.
Severe cases use a probability rule tuned on out-of-fold train predictions.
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
    METRICS_V3_PATH,
    MODELS_DIR,
    RANDOM_STATE,
    REPORTS_DIR,
    TEST_LIST_PATH,
    TRAINING_DATA_CSV,
)

MODEL_VERSION = "v4"
SEVERITY_LABELS = ["Mild", "Moderate", "Severe"]
N_CV_SPLITS = 5

# Grids fixed by the v3 protocol (config.py is not edited in this step).
RF_N_ESTIMATORS = 200
RF_MIN_SAMPLES_LEAF = (2, 4)
RF_MAX_DEPTH = (None, 20)
T_SEVERE_GRID = (0.20, 0.25, 0.30, 0.35, 0.40, 0.45, 0.50)
TESTS_THRESHOLD_GRID = (0.2, 0.3, 0.4, 0.5)
SEVERE_RECALL_TARGET = 0.80
MACRO_F1_DROP_MAX = 0.03

# Prefer RandomForest when its CV score is within this margin of the best model
# (comparable accuracy + TreeSHAP + better-calibrated probabilities).
RF_NEAR_TIE_MARGIN = 0.005
# Tests selection is limited to tree models so TreeSHAP explanations work.
TREE_TESTS_MODELS = ("DecisionTree", "RandomForest")
METRICS_V4_NB_PATH = MODELS_DIR / "metrics_v4_nb.json"
RF_NEAR_TIE_REASON = (
    f"CV score within {RF_NEAR_TIE_MARGIN} of best; chose RandomForest for "
    "comparable accuracy + TreeSHAP explanations + better calibrated probabilities"
)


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
    FEATURE_LIST_PATH.write_text(
        json.dumps(feature_list, indent=2), encoding="utf-8"
    )
    print("Encoded text gender -> is_female (0/1); updated feature_list.json")
    return data, feature_list


def _severity_estimator(model_name: str, rf_params: dict | None = None):
    """class_weight='balanced' only on DT/RF severity models."""
    if model_name == "DecisionTree":
        return DecisionTreeClassifier(
            max_depth=12,
            min_samples_leaf=3,
            class_weight="balanced",
            random_state=RANDOM_STATE,
        )
    if model_name == "NaiveBayes":
        return GaussianNB()
    if model_name == "RandomForest":
        params = rf_params or {"min_samples_leaf": 2, "max_depth": None}
        return RandomForestClassifier(
            n_estimators=RF_N_ESTIMATORS,
            min_samples_leaf=params["min_samples_leaf"],
            max_depth=params["max_depth"],
            class_weight="balanced",
            random_state=RANDOM_STATE,
            n_jobs=-1,
        )
    raise ValueError(f"Unknown model: {model_name}")


def _tests_estimator(model_name: str, rf_params: dict | None = None):
    """Tests models are never class-weighted."""
    if model_name == "DecisionTree":
        return DecisionTreeClassifier(
            max_depth=12,
            min_samples_leaf=3,
            random_state=RANDOM_STATE,
        )
    if model_name == "NaiveBayes":
        return MultiOutputClassifier(BernoulliNB())
    if model_name == "RandomForest":
        params = rf_params or {"min_samples_leaf": 2, "max_depth": None}
        return RandomForestClassifier(
            n_estimators=RF_N_ESTIMATORS,
            min_samples_leaf=params["min_samples_leaf"],
            max_depth=params["max_depth"],
            random_state=RANDOM_STATE,
            n_jobs=-1,
        )
    raise ValueError(f"Unknown model: {model_name}")


def _group_folds(x_data, y_data, groups):
    """GroupKFold is deterministic (no random_state parameter in sklearn)."""
    folder = GroupKFold(n_splits=N_CV_SPLITS)
    return folder.split(x_data, y_data, groups)


def _cv_severity(estimator, x_data, y_data, groups) -> tuple[float, float]:
    scores: list[float] = []
    for train_idx, test_idx in _group_folds(x_data, y_data, groups):
        model = clone(estimator)
        model.fit(x_data[train_idx], y_data[train_idx])
        pred = model.predict(x_data[test_idx])
        scores.append(
            float(
                f1_score(
                    y_data[test_idx], pred, average="macro", zero_division=0
                )
            )
        )
    return float(np.mean(scores)), float(np.std(scores))


def _cv_tests(estimator, x_data, y_data, groups) -> dict[str, float]:
    micro_scores: list[float] = []
    macro_scores: list[float] = []
    for train_idx, test_idx in _group_folds(x_data, y_data, groups):
        model = clone(estimator)
        model.fit(x_data[train_idx], y_data[train_idx])
        pred = model.predict(x_data[test_idx])
        y_true = y_data[test_idx]
        micro_scores.append(
            float(f1_score(y_true, pred, average="micro", zero_division=0))
        )
        macro_scores.append(
            float(f1_score(y_true, pred, average="macro", zero_division=0))
        )
    return {
        "micro_f1_mean": float(np.mean(micro_scores)),
        "micro_f1_std": float(np.std(micro_scores)),
        "macro_f1_mean": float(np.mean(macro_scores)),
        "macro_f1_std": float(np.std(macro_scores)),
    }


def _positive_proba_matrix(tests_model, x_data: np.ndarray) -> np.ndarray:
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


def _oof_severity_proba(estimator, x_data, y_data, groups) -> np.ndarray:
    """Out-of-fold class probabilities on TRAIN. Columns follow SEVERITY_LABELS."""
    oof = np.zeros((len(y_data), len(SEVERITY_LABELS)), dtype=float)
    for train_idx, test_idx in _group_folds(x_data, y_data, groups):
        model = clone(estimator)
        model.fit(x_data[train_idx], y_data[train_idx])
        proba = model.predict_proba(x_data[test_idx])
        for col_idx, class_name in enumerate(model.classes_):
            label_idx = SEVERITY_LABELS.index(str(class_name))
            oof[test_idx, label_idx] = proba[:, col_idx]
    return oof


def _oof_tests_proba(estimator, x_data, y_data, groups) -> np.ndarray:
    n_tests = y_data.shape[1]
    oof = np.zeros((len(y_data), n_tests), dtype=float)
    for train_idx, test_idx in _group_folds(x_data, y_data, groups):
        model = clone(estimator)
        model.fit(x_data[train_idx], y_data[train_idx])
        oof[test_idx] = _positive_proba_matrix(model, x_data[test_idx])
    return oof


def _argmax_labels(proba: np.ndarray) -> np.ndarray:
    indexes = np.argmax(proba, axis=1)
    return np.array([SEVERITY_LABELS[i] for i in indexes])


def _rule_labels(proba: np.ndarray, t_severe: float) -> np.ndarray:
    """If P(Severe) >= t -> Severe, else argmax of Mild vs Moderate."""
    severe_idx = SEVERITY_LABELS.index("Severe")
    mild_idx = SEVERITY_LABELS.index("Mild")
    moderate_idx = SEVERITY_LABELS.index("Moderate")
    labels: list[str] = []
    for row in proba:
        if float(row[severe_idx]) >= t_severe:
            labels.append("Severe")
        elif float(row[mild_idx]) >= float(row[moderate_idx]):
            labels.append("Mild")
        else:
            labels.append("Moderate")
    return np.array(labels)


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


def _severity_score_dict(y_true, y_pred) -> dict[str, float]:
    return {
        "accuracy": float(accuracy_score(y_true, y_pred)),
        "macro_precision": float(
            precision_score(y_true, y_pred, average="macro", zero_division=0)
        ),
        "macro_recall": float(
            recall_score(y_true, y_pred, average="macro", zero_division=0)
        ),
        "macro_f1": float(
            f1_score(y_true, y_pred, average="macro", zero_division=0)
        ),
        "severe_recall": _severe_recall(y_true, y_pred),
    }


def _tests_metrics_from_pred(y_true: np.ndarray, y_pred: np.ndarray) -> dict:
    positive_mask = y_true.sum(axis=0) >= 1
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
        "macro_f1": float(
            f1_score(y_true, y_pred, average="macro", zero_division=0)
        ),
        "macro_f1_active_labels": macro_active,
        "n_tests_zero_positives_in_eval": int((~positive_mask).sum()),
        "n_tests_with_positives_in_eval": n_active,
        "hamming_loss": float(hamming_loss(y_true, y_pred)),
        "subset_accuracy": float(accuracy_score(y_true, y_pred)),
    }


def _search_random_forest_severity(x_train, y_sev, groups) -> tuple[dict, float, float, list]:
    best = None
    grid_rows: list[dict] = []
    print("  RF severity grid (CV macro F1):")
    for leaf in RF_MIN_SAMPLES_LEAF:
        for depth in RF_MAX_DEPTH:
            params = {"min_samples_leaf": leaf, "max_depth": depth}
            estimator = _severity_estimator("RandomForest", params)
            mean_f1, std_f1 = _cv_severity(estimator, x_train, y_sev, groups)
            depth_label = "None" if depth is None else str(depth)
            print(
                f"    leaf={leaf} max_depth={depth_label}  "
                f"CV macro F1={mean_f1:.4f} +/- {std_f1:.4f}"
            )
            row = {
                "min_samples_leaf": leaf,
                "max_depth": depth,
                "cv_macro_f1_mean": mean_f1,
                "cv_macro_f1_std": std_f1,
            }
            grid_rows.append(row)
            rank = (mean_f1, -std_f1)
            if best is None or rank > best[0]:
                best = (rank, params, mean_f1, std_f1)
    assert best is not None
    return best[1], best[2], best[3], grid_rows


def _search_random_forest_tests(x_train, y_tests, groups) -> tuple[dict, dict, list]:
    best = None
    grid_rows: list[dict] = []
    print("  RF tests grid (CV micro F1, tie-break macro F1):")
    for leaf in RF_MIN_SAMPLES_LEAF:
        for depth in RF_MAX_DEPTH:
            params = {"min_samples_leaf": leaf, "max_depth": depth}
            estimator = _tests_estimator("RandomForest", params)
            scores = _cv_tests(estimator, x_train, y_tests, groups)
            depth_label = "None" if depth is None else str(depth)
            print(
                f"    leaf={leaf} max_depth={depth_label}  "
                f"CV micro F1={scores['micro_f1_mean']:.4f} +/- {scores['micro_f1_std']:.4f}  "
                f"macro F1={scores['macro_f1_mean']:.4f} +/- {scores['macro_f1_std']:.4f}"
            )
            row = {"min_samples_leaf": leaf, "max_depth": depth, **scores}
            grid_rows.append(row)
            rank = (
                scores["micro_f1_mean"],
                scores["macro_f1_mean"],
                -scores["micro_f1_std"],
            )
            if best is None or rank > best[0]:
                best = (rank, params, scores)
    assert best is not None
    return best[1], best[2], grid_rows


def _choose_t_severe(y_true, oof_proba) -> tuple[float, list[dict], str]:
    argmax_pred = _argmax_labels(oof_proba)
    argmax_f1 = float(
        f1_score(y_true, argmax_pred, average="macro", zero_division=0)
    )
    argmax_severe = _severe_recall(y_true, argmax_pred)
    print(
        f"  OOF argmax: Severe recall={argmax_severe:.4f}  "
        f"macro F1={argmax_f1:.4f}"
    )
    print("  t_severe grid (OOF only):")
    print(f"  {'t':>6}  {'Severe recall':>14}  {'macro F1':>10}")
    grid: list[dict] = []
    for t_value in T_SEVERE_GRID:
        pred = _rule_labels(oof_proba, t_value)
        severe_rec = _severe_recall(y_true, pred)
        macro_f1 = float(
            f1_score(y_true, pred, average="macro", zero_division=0)
        )
        print(f"  {t_value:6.2f}  {severe_rec:14.4f}  {macro_f1:10.4f}")
        grid.append(
            {
                "t_severe": float(t_value),
                "severe_recall": severe_rec,
                "macro_f1": macro_f1,
            }
        )

    meeting = [row for row in grid if row["severe_recall"] >= SEVERE_RECALL_TARGET]
    if meeting:
        # Highest t; if several share it, keep the best macro F1.
        meeting.sort(
            key=lambda row: (row["t_severe"], row["macro_f1"]), reverse=True
        )
        chosen = meeting[0]
        reason = (
            f"highest t_severe with OOF Severe recall >= {SEVERE_RECALL_TARGET:.2f}"
            " (tie-break macro F1)"
        )
        print(
            f"  chosen t_severe={chosen['t_severe']}  "
            f"Severe recall={chosen['severe_recall']:.4f}  "
            f"macro F1={chosen['macro_f1']:.4f}"
        )
        print(f"  reason: {reason}")
        return float(chosen["t_severe"]), grid, reason

    floor = argmax_f1 - MACRO_F1_DROP_MAX
    eligible = [row for row in grid if row["macro_f1"] >= floor - 1e-12]
    if not eligible:
        raise RuntimeError(
            "No t_severe reaches Severe recall "
            f"{SEVERE_RECALL_TARGET:.2f}, and none stay within "
            f"{MACRO_F1_DROP_MAX:.2f} macro F1 of argmax "
            f"({argmax_f1:.4f}). Stopping instead of inventing a rule."
        )
    eligible.sort(
        key=lambda row: (row["severe_recall"], row["macro_f1"], row["t_severe"]),
        reverse=True,
    )
    chosen = eligible[0]
    reason = (
        f"no t reached Severe recall {SEVERE_RECALL_TARGET:.2f}; "
        f"best OOF Severe recall with macro F1 drop <= {MACRO_F1_DROP_MAX:.2f} "
        f"from argmax ({argmax_f1:.4f})"
    )
    print(
        f"  chosen t_severe={chosen['t_severe']}  "
        f"Severe recall={chosen['severe_recall']:.4f}  "
        f"macro F1={chosen['macro_f1']:.4f}"
    )
    print(f"  reason: {reason}")
    return float(chosen["t_severe"]), grid, reason


def _choose_tests_threshold(y_true, oof_proba) -> tuple[float, list[dict]]:
    print("  tests threshold grid (OOF micro F1):")
    print(f"  {'threshold':>10}  {'micro F1':>10}")
    grid: list[dict] = []
    for threshold in TESTS_THRESHOLD_GRID:
        pred = (oof_proba >= threshold).astype(int)
        micro = float(f1_score(y_true, pred, average="micro", zero_division=0))
        print(f"  {threshold:10.1f}  {micro:10.4f}")
        grid.append({"threshold": float(threshold), "micro_f1": micro})
    # Best micro F1; exact ties keep the higher threshold.
    best = max(grid, key=lambda row: (row["micro_f1"], row["threshold"]))
    print(f"  chosen tests_threshold={best['threshold']}  micro F1={best['micro_f1']:.4f}")
    return float(best["threshold"]), grid


def _print_cv_table(rows: list[dict], best_sev: str, best_tests: str) -> None:
    headers = [
        "Model",
        "Sev CV F1",
        "Tests CV micro",
        "Tests CV macro",
    ]
    lines: list[list[str]] = []
    for row in rows:
        marker = ""
        if row["model_name"] == best_sev:
            marker += " [SEV]"
        if row["model_name"] == best_tests:
            marker += " [TESTS]"
        lines.append(
            [
                row["model_name"] + marker,
                f"{row['sev_mean']:.3f}+/-{row['sev_std']:.3f}",
                f"{row['tests_micro_mean']:.3f}+/-{row['tests_micro_std']:.3f}",
                f"{row['tests_macro_mean']:.3f}+/-{row['tests_macro_std']:.3f}",
            ]
        )
    widths = [
        max(len(headers[i]), *(len(line[i]) for line in lines))
        for i in range(len(headers))
    ]
    bar = "  ".join(headers[i].ljust(widths[i]) for i in range(len(headers)))
    print("\n" + "=" * len(bar))
    print("CV COMPARISON (TRAIN GroupKFold only — TEST not used)")
    print("=" * len(bar))
    print(bar)
    print("-" * len(bar))
    for line in lines:
        print("  ".join(line[i].ljust(widths[i]) for i in range(len(headers))))
    print("=" * len(bar))
    print(f"Best SEVERITY: {best_sev}  (highest CV severity macro F1)")
    print(
        f"Best TESTS:    {best_tests}  "
        "(tree models only for SHAP; highest CV tests micro F1, tie-break macro F1)"
    )


def _print_final_table(argmax_scores: dict, rule_scores: dict, tests_scores: dict) -> None:
    print("\nFINAL TEST (scored once)")
    print(f"{'metric':<18} {'argmax':>10} {'t_severe':>10}")
    for key in (
        "accuracy",
        "macro_precision",
        "macro_recall",
        "macro_f1",
        "severe_recall",
    ):
        print(f"{key:<18} {argmax_scores[key]:10.4f} {rule_scores[key]:10.4f}")
    print("\nTests @ chosen threshold:")
    for key in (
        "micro_f1",
        "macro_f1",
        "macro_f1_active_labels",
        "hamming_loss",
        "subset_accuracy",
    ):
        print(f"  {key}: {tests_scores[key]:.4f}")
    print(
        f"  zero-positive tests in TEST: "
        f"{tests_scores['n_tests_zero_positives_in_eval']}"
    )


def _save_confusion_matrix(y_true, y_pred, title: str, output_path: Path) -> None:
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
        title=title,
    )
    plt.setp(ax.get_xticklabels(), rotation=45, ha="right")
    limit = matrix.max() / 2.0 if matrix.max() else 0.5
    for row_idx in range(matrix.shape[0]):
        for col_idx in range(matrix.shape[1]):
            ax.text(
                col_idx,
                row_idx,
                str(matrix[row_idx, col_idx]),
                ha="center",
                va="center",
                color="white" if matrix[row_idx, col_idx] > limit else "black",
            )
    fig.tight_layout()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(output_path, dpi=150)
    plt.close(fig)


def _save_comparison_chart(rows: list[dict], output_path: Path) -> None:
    names = [row["model_name"] for row in rows]
    sev = [row["sev_mean"] for row in rows]
    micro = [row["tests_micro_mean"] for row in rows]
    macro = [row["tests_macro_mean"] for row in rows]
    x_pos = np.arange(len(names))
    width = 0.25
    fig, ax = plt.subplots(figsize=(8, 5))
    ax.bar(x_pos - width, sev, width, label="CV severity macro F1")
    ax.bar(x_pos, micro, width, label="CV tests micro F1")
    ax.bar(x_pos + width, macro, width, label="CV tests macro F1")
    ax.set_xticks(x_pos)
    ax.set_xticklabels(names)
    ax.set_ylim(0, 1.05)
    ax.set_ylabel("CV mean score")
    ax.set_title("Model comparison (train CV)")
    ax.legend()
    fig.tight_layout()
    output_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(output_path, dpi=150)
    plt.close(fig)


def _json_ready(value):
    if isinstance(value, dict):
        return {str(k): _json_ready(v) for k, v in value.items()}
    if isinstance(value, (list, tuple)):
        return [_json_ready(v) for v in value]
    if isinstance(value, (np.floating,)):
        return float(value)
    if isinstance(value, (np.integer,)):
        return int(value)
    if isinstance(value, (np.bool_,)):
        return bool(value)
    return value


def _choose_with_rf_near_tie(
    cv_rows: list[dict],
    *,
    score_key: str,
    secondary_keys: list[str],
    base_reason: str,
) -> tuple[dict, str]:
    """
    Pick the highest-CV model, then prefer RandomForest if its primary CV score
    is within RF_NEAR_TIE_MARGIN of that best score.
    """
    def rank_tuple(row: dict) -> tuple:
        return (row[score_key], *(row[key] for key in secondary_keys))

    raw_best = max(cv_rows, key=rank_tuple)
    rf_row = next(row for row in cv_rows if row["model_name"] == "RandomForest")
    gap = float(raw_best[score_key]) - float(rf_row[score_key])

    if raw_best["model_name"] == "RandomForest":
        return raw_best, base_reason

    if gap < RF_NEAR_TIE_MARGIN:
        reason = (
            f"{RF_NEAR_TIE_REASON} "
            f"(raw best={raw_best['model_name']} "
            f"{score_key}={raw_best[score_key]:.4f}, "
            f"RF={rf_row[score_key]:.4f}, gap={gap:.4f})"
        )
        return rf_row, reason

    return raw_best, base_reason


def _metric_cell(metrics: dict | None, path: list[str], fmt: str | None = None) -> str:
    if metrics is None:
        return "—"
    value: object = metrics
    for key in path:
        if not isinstance(value, dict) or key not in value:
            return "—"
        value = value[key]
    if fmt is None:
        return str(value)
    try:
        return fmt.format(float(value))
    except (TypeError, ValueError):
        return str(value)


def _print_version_comparison(metrics_v4: dict) -> None:
    """Print v3 vs v4-NB vs current v4 TEST / selection metrics."""
    print("\n" + "=" * 72)
    print("v3 vs v4-NB vs v4 COMPARISON")
    print("=" * 72)

    metrics_v3 = None
    if METRICS_V3_PATH.is_file():
        metrics_v3 = json.loads(METRICS_V3_PATH.read_text(encoding="utf-8"))
    else:
        print(f"No {METRICS_V3_PATH.name} — column will be empty.")

    metrics_nb = None
    if METRICS_V4_NB_PATH.is_file():
        metrics_nb = json.loads(METRICS_V4_NB_PATH.read_text(encoding="utf-8"))
    else:
        print(f"No {METRICS_V4_NB_PATH.name} — column will be empty.")

    specs = [
        ("Best severity", ["selection", "best_severity_model"], None),
        ("Best tests", ["selection", "best_tests_model"], None),
        ("Sev CV macro F1", ["selection", "best_severity_cv_macro_f1_mean"], "{:.4f}"),
        ("Tests CV micro F1", ["selection", "best_tests_cv_micro_f1_mean"], "{:.4f}"),
        ("t_severe", ["t_severe"], None),
        ("tests_threshold", ["tests_threshold"], None),
        ("TEST acc (argmax)", ["final_test", "severity_argmax", "accuracy"], "{:.4f}"),
        (
            "TEST macro F1 (t_severe)",
            ["final_test", "severity_t_severe_rule", "macro_f1"],
            "{:.4f}",
        ),
        ("Severe recall (TEST)", ["severe_recall_test"], "{:.4f}"),
        ("Tests micro F1 (TEST)", ["final_test", "tests", "micro_f1"], "{:.4f}"),
        ("Tests macro F1 (TEST)", ["final_test", "tests", "macro_f1"], "{:.4f}"),
    ]
    header = f"{'metric':<28} {'v3':>12} {'v4-NB':>12} {'v4':>12}"
    print(header)
    print("-" * len(header))
    for label, path, fmt in specs:
        print(
            f"{label:<28} "
            f"{_metric_cell(metrics_v3, path, fmt):>12} "
            f"{_metric_cell(metrics_nb, path, fmt):>12} "
            f"{_metric_cell(metrics_v4, path, fmt):>12}"
        )
    print("=" * 72)


def train_all() -> dict:
    print("=" * 60)
    print("TRAIN MODELS v4 — select on TRAIN CV, score TEST once")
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

    # ------------------------------------------------------------------
    # 2. Model selection on TRAIN only
    # ------------------------------------------------------------------
    print("\n--- Random forest grid on TRAIN CV ---")
    sev_rf_params, sev_rf_mean, sev_rf_std, sev_rf_grid = (
        _search_random_forest_severity(x_train, y_sev_train, groups_train)
    )
    tst_rf_params, tst_rf_scores, tst_rf_grid = _search_random_forest_tests(
        x_train, y_tst_train, groups_train
    )
    print(
        "  best RF severity: "
        f"leaf={sev_rf_params['min_samples_leaf']} "
        f"max_depth={sev_rf_params['max_depth']}  "
        f"CV macro F1={sev_rf_mean:.4f} +/- {sev_rf_std:.4f}"
    )
    print(
        "  best RF tests: "
        f"leaf={tst_rf_params['min_samples_leaf']} "
        f"max_depth={tst_rf_params['max_depth']}  "
        f"CV micro F1={tst_rf_scores['micro_f1_mean']:.4f}"
    )

    print("\n--- CV for DecisionTree and NaiveBayes (TRAIN only) ---")
    cv_rows: list[dict] = []
    for model_name in ("DecisionTree", "NaiveBayes", "RandomForest"):
        if model_name == "RandomForest":
            sev_mean, sev_std = sev_rf_mean, sev_rf_std
            tests_cv = tst_rf_scores
        else:
            sev_mean, sev_std = _cv_severity(
                _severity_estimator(model_name),
                x_train,
                y_sev_train,
                groups_train,
            )
            tests_cv = _cv_tests(
                _tests_estimator(model_name),
                x_train,
                y_tst_train,
                groups_train,
            )
            print(
                f"  {model_name}: sev CV F1={sev_mean:.4f} +/- {sev_std:.4f}  "
                f"tests micro={tests_cv['micro_f1_mean']:.4f} +/- {tests_cv['micro_f1_std']:.4f}  "
                f"macro={tests_cv['macro_f1_mean']:.4f} +/- {tests_cv['macro_f1_std']:.4f}"
            )
        cv_rows.append(
            {
                "model_name": model_name,
                "sev_mean": sev_mean,
                "sev_std": sev_std,
                "tests_micro_mean": tests_cv["micro_f1_mean"],
                "tests_micro_std": tests_cv["micro_f1_std"],
                "tests_macro_mean": tests_cv["macro_f1_mean"],
                "tests_macro_std": tests_cv["macro_f1_std"],
            }
        )

    sev_base_reason = "highest CV severity macro F1 on TRAIN GroupKFold"
    tests_base_reason = (
        "highest CV tests micro F1 among tree models "
        f"({', '.join(TREE_TESTS_MODELS)}) on TRAIN GroupKFold; "
        "tie-break CV macro F1; NaiveBayes kept in CV table only "
        "(excluded from selection for TreeSHAP explainability)"
    )
    # Severity: highest mean, then lower std. Near-tie still keys off mean gap only.
    best_sev_row, sev_reason = _choose_with_rf_near_tie(
        [
            {
                **row,
                # pack -std into a secondary so lower std ranks higher
                "sev_neg_std": -row["sev_std"],
            }
            for row in cv_rows
        ],
        score_key="sev_mean",
        secondary_keys=["sev_neg_std"],
        base_reason=sev_base_reason,
    )
    # Map packed row back to the original cv_rows entry
    best_sev_row = next(
        row for row in cv_rows if row["model_name"] == best_sev_row["model_name"]
    )
    # Tests: tree models only (SHAP TreeExplainer). NB still reported in CV.
    tree_tests_rows = [
        row for row in cv_rows if row["model_name"] in TREE_TESTS_MODELS
    ]
    if not tree_tests_rows:
        raise RuntimeError("No tree-model CV rows available for tests selection")
    best_tst_row, tests_reason = _choose_with_rf_near_tie(
        tree_tests_rows,
        score_key="tests_micro_mean",
        secondary_keys=["tests_macro_mean"],
        base_reason=tests_base_reason,
    )
    nb_row = next(row for row in cv_rows if row["model_name"] == "NaiveBayes")
    nb_gap = float(nb_row["tests_micro_mean"]) - float(best_tst_row["tests_micro_mean"])
    if nb_gap > 0:
        tests_model_selection_note = (
            f"{best_tst_row['model_name']} chosen for SHAP explainability; "
            f"NaiveBayes CV micro F1 was {nb_gap:.4f} higher"
        )
    else:
        tests_model_selection_note = (
            f"{best_tst_row['model_name']} chosen for SHAP explainability; "
            f"NaiveBayes CV micro F1 was {-nb_gap:.4f} lower or equal"
        )
    best_severity_name = best_sev_row["model_name"]
    best_tests_name = best_tst_row["model_name"]
    _print_cv_table(cv_rows, best_severity_name, best_tests_name)
    print(f"Severity choice reason: {sev_reason}")
    print(f"Tests choice reason:    {tests_reason}")
    print(f"Tests selection note:   {tests_model_selection_note}")

    sev_params = sev_rf_params if best_severity_name == "RandomForest" else None
    tst_params = tst_rf_params if best_tests_name == "RandomForest" else None

    # ------------------------------------------------------------------
    # 3–5. OOF probabilities and threshold rules (TRAIN only)
    # ------------------------------------------------------------------
    print(f"\n--- OOF severity probabilities ({best_severity_name}) ---")
    oof_sev = _oof_severity_proba(
        _severity_estimator(best_severity_name, sev_params),
        x_train,
        y_sev_train,
        groups_train,
    )
    t_severe, t_grid, t_reason = _choose_t_severe(y_sev_train, oof_sev)

    print(f"\n--- OOF tests probabilities ({best_tests_name}) ---")
    oof_tests = _oof_tests_proba(
        _tests_estimator(best_tests_name, tst_params),
        x_train,
        y_tst_train,
        groups_train,
    )
    tests_threshold, tests_grid = _choose_tests_threshold(y_tst_train, oof_tests)

    # ------------------------------------------------------------------
    # 6. Refit on the full TRAIN set
    # ------------------------------------------------------------------
    print("\n--- Refit chosen models on full TRAIN ---")
    severity_model = _severity_estimator(best_severity_name, sev_params)
    tests_model = _tests_estimator(best_tests_name, tst_params)
    severity_model.fit(x_train, y_sev_train)
    tests_model.fit(x_train, y_tst_train)

    # ------------------------------------------------------------------
    # 7. TEST once
    # ------------------------------------------------------------------
    print("\n--- FINAL TEST EVALUATION (once) ---")
    train_pred_argmax = severity_model.predict(x_train)
    train_accuracy = float(accuracy_score(y_sev_train, train_pred_argmax))

    test_proba = severity_model.predict_proba(x_test)
    aligned = np.zeros((len(x_test), len(SEVERITY_LABELS)))
    for col_idx, class_name in enumerate(severity_model.classes_):
        aligned[:, SEVERITY_LABELS.index(str(class_name))] = test_proba[:, col_idx]
    argmax_pred = _argmax_labels(aligned)
    rule_pred = _rule_labels(aligned, t_severe)
    argmax_scores = _severity_score_dict(y_sev_test, argmax_pred)
    rule_scores = _severity_score_dict(y_sev_test, rule_pred)
    test_accuracy_argmax = argmax_scores["accuracy"]

    tests_proba = _positive_proba_matrix(tests_model, x_test)
    tests_pred = (tests_proba >= tests_threshold).astype(int)
    tests_scores = _tests_metrics_from_pred(y_tst_test, tests_pred)

    print(
        f"Severity TRAIN acc (argmax)={train_accuracy:.4f}  "
        f"TEST acc (argmax)={test_accuracy_argmax:.4f}  "
        f"gap={train_accuracy - test_accuracy_argmax:.4f}"
    )
    print(
        f"Severe recall TEST argmax={argmax_scores['severe_recall']:.4f}  "
        f"with t_severe={t_severe} -> {rule_scores['severe_recall']:.4f}"
    )
    _print_final_table(argmax_scores, rule_scores, tests_scores)

    rf_params = {
        "n_estimators": RF_N_ESTIMATORS,
        "severity": sev_params,
        "tests": tst_params,
        "severity_grid_best": sev_rf_params,
        "tests_grid_best": tst_rf_params,
    }

    MODELS_DIR.mkdir(parents=True, exist_ok=True)
    REPORTS_DIR.mkdir(parents=True, exist_ok=True)

    best_bundle = {
        "severity_model": severity_model,
        "severity_model_name": best_severity_name,
        "tests_model": tests_model,
        "tests_model_name": best_tests_name,
        "t_severe": t_severe,
        "tests_threshold": tests_threshold,
        "rf_params": rf_params,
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
            "best_severity_reason": sev_reason,
            "best_severity_cv_macro_f1_mean": best_sev_row["sev_mean"],
            "best_severity_cv_macro_f1_std": best_sev_row["sev_std"],
            "best_tests_model": best_tests_name,
            "best_tests_reason": tests_reason,
            "best_tests_cv_micro_f1_mean": best_tst_row["tests_micro_mean"],
            "best_tests_cv_macro_f1_mean": best_tst_row["tests_macro_mean"],
            "tests_model_selection_note": tests_model_selection_note,
            "tests_selection_pool": list(TREE_TESTS_MODELS),
            "rf_near_tie_margin": RF_NEAR_TIE_MARGIN,
            "naivebayes_tests_cv_micro_f1_mean": nb_row["tests_micro_mean"],
            "naivebayes_tests_cv_macro_f1_mean": nb_row["tests_macro_mean"],
        },
        "rf_params": rf_params,
        "rf_severity_grid": sev_rf_grid,
        "rf_tests_grid": tst_rf_grid,
        "t_severe": t_severe,
        "t_severe_reason": t_reason,
        "t_severe_grid": t_grid,
        "tests_threshold": tests_threshold,
        "threshold": tests_threshold,
        "tests_threshold_grid": tests_grid,
        "cv": {
            row["model_name"]: {
                "severity_macro_f1_mean": row["sev_mean"],
                "severity_macro_f1_std": row["sev_std"],
                "tests_micro_f1_mean": row["tests_micro_mean"],
                "tests_micro_f1_std": row["tests_micro_std"],
                "tests_macro_f1_mean": row["tests_macro_mean"],
                "tests_macro_f1_std": row["tests_macro_std"],
                "chosen_for_severity": row["model_name"] == best_severity_name,
                "chosen_for_tests": row["model_name"] == best_tests_name,
            }
            for row in cv_rows
        },
        "models": {
            row["model_name"]: {
                "severity": {
                    "cv_macro_f1_mean": row["sev_mean"],
                    "cv_macro_f1_std": row["sev_std"],
                    "cv_macro_f1": f"{row['sev_mean']:.4f} +/- {row['sev_std']:.4f}",
                },
                "tests": {
                    "micro_f1": row["tests_micro_mean"],
                    "macro_f1": row["tests_macro_mean"],
                    "micro_f1_std": row["tests_micro_std"],
                    "macro_f1_std": row["tests_macro_std"],
                },
                "chosen_for_severity": row["model_name"] == best_severity_name,
                "chosen_for_tests": row["model_name"] == best_tests_name,
            }
            for row in cv_rows
        },
        "final_test": {
            "severity_train_accuracy_argmax": train_accuracy,
            "severity_argmax": argmax_scores,
            "severity_t_severe_rule": rule_scores,
            "tests": tests_scores,
            "overfit_gap_argmax": train_accuracy - test_accuracy_argmax,
        },
        "severe_recall_test": rule_scores["severe_recall"],
        "severe_recall_test_argmax": argmax_scores["severe_recall"],
    }
    metrics_path = MODELS_DIR / "metrics.json"
    metrics_path.write_text(
        json.dumps(_json_ready(metrics_payload), indent=2), encoding="utf-8"
    )

    cm_path = REPORTS_DIR / "confusion_matrix_best.png"
    _save_confusion_matrix(
        y_sev_test,
        rule_pred,
        f"Severity confusion ({best_severity_name}, t_severe={t_severe})",
        cm_path,
    )
    cmp_path = REPORTS_DIR / "model_comparison.png"
    _save_comparison_chart(cv_rows, cmp_path)

    ready_metrics = _json_ready(metrics_payload)
    _print_version_comparison(ready_metrics)

    from src.analyze_tests import analyze_per_test_f1

    per_test_path = REPORTS_DIR / "per_test_f1_v4.csv"
    analyze_per_test_f1(
        y_true=y_tst_test,
        y_pred=tests_pred,
        test_list=test_list,
        output_path=per_test_path,
    )

    print("\n--- Saved ---")
    print(f"Best model   -> {best_path}")
    print(f"Metrics      -> {metrics_path}")
    print(f"Confusion    -> {cm_path}")
    print(f"Comparison   -> {cmp_path}")
    print(f"Per-test F1  -> {per_test_path}")
    print("\nDone.")
    return ready_metrics


if __name__ == "__main__":
    train_all()
