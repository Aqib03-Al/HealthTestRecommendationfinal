"""
SHAP reasons for one prediction.

TreeExplainer is built once per saved model and reused.
shap 0.51 returns:
  severity: (n_rows, n_features, n_classes) in model.classes_ order
  tests:    (n_rows, n_features, n_tests * n_classes)
            class 1 of test i is column i * n_classes + 1
Node values for the multi-output forest are normalized across every
output at once, so those SHAP numbers are scaled by 1/n_tests.
Sign and rank are unchanged, which is all the top-3 reasons need.
"""

from __future__ import annotations

from typing import Any

import numpy as np
import shap

_SKIP_AS_REASON = {"gender", "is_female"}
_NUMERIC_FEATURES = {"age", "duration_days", "intensity", "frequency"}
_CONTEXT_FEATURES = _SKIP_AS_REASON | _NUMERIC_FEATURES | {
    "has_diabetes",
    "has_hypertension",
    "has_asthma",
}
_TOP_N = 3

# Explainers and the last SHAP matrix, so repeat calls on one row stay cheap.
_cache: dict[str, Any] = {
    "severity_id": None,
    "severity_explainer": None,
    "tests_id": None,
    "tests_explainer": None,
    "severity_key": None,
    "severity_values": None,
    "tests_key": None,
    "tests_values": None,
}


def _bundle() -> dict[str, Any]:
    from src.predict import load_model

    return load_model()


def _as_row(x_row: np.ndarray) -> np.ndarray:
    """One patient as shape (1, n_features)."""
    row = np.asarray(x_row, dtype=float)
    if row.ndim == 1:
        row = row.reshape(1, -1)
    if row.ndim != 2 or row.shape[0] != 1:
        raise ValueError(f"X_row must be one patient, got shape {row.shape}")
    return row


def _row_key(row: np.ndarray) -> bytes:
    return np.ascontiguousarray(row).tobytes()


def _explainer(model, cache_id_key: str, cache_explainer_key: str):
    model_id = id(model)
    if _cache[cache_id_key] != model_id or _cache[cache_explainer_key] is None:
        _cache[cache_id_key] = model_id
        _cache[cache_explainer_key] = shap.TreeExplainer(model)
        # A new model invalidates any SHAP matrix stored for the old one.
        if cache_id_key == "severity_id":
            _cache["severity_key"] = None
            _cache["severity_values"] = None
        else:
            _cache["tests_key"] = None
            _cache["tests_values"] = None
    return _cache[cache_explainer_key]


def _shap_matrix(model, row: np.ndarray, *, which: str) -> np.ndarray:
    """SHAP values for this one row. Cached until the row or model changes."""
    key_name = f"{which}_key"
    value_name = f"{which}_values"
    key = _row_key(row)
    if _cache[key_name] == key and _cache[value_name] is not None:
        return _cache[value_name]

    if which == "severity":
        explainer = _explainer(model, "severity_id", "severity_explainer")
    else:
        explainer = _explainer(model, "tests_id", "tests_explainer")
    values = np.asarray(explainer.shap_values(row))
    _cache[key_name] = key
    _cache[value_name] = values
    return values


def _output_vector(shap_values: np.ndarray, output_index: int) -> np.ndarray:
    """One output column for the single patient row."""
    values = np.asarray(shap_values)
    if values.ndim == 3:
        return np.asarray(values[0, :, output_index], dtype=float)
    if values.ndim == 2:
        return np.asarray(values[:, output_index], dtype=float)
    raise ValueError(f"Unexpected SHAP shape {values.shape}")


def _fmt_number(value: float) -> str:
    number = float(value)
    if abs(number - round(number)) < 1e-6:
        return str(int(round(number)))
    return f"{number:.1f}"


def _readable_name(name: str, value: float) -> str | None:
    """Human phrase for a feature. Gender is never a reason."""
    if name in _SKIP_AS_REASON:
        return None
    if name == "intensity":
        return f"intensity {_fmt_number(value)}/10"
    if name == "duration_days":
        unit = "day" if abs(float(value) - 1.0) < 1e-9 else "days"
        return f"symptoms for {_fmt_number(value)} {unit}"
    if name == "age":
        return f"age {_fmt_number(value)}"
    if name == "frequency":
        return f"frequency {_fmt_number(value)}"
    if name.startswith("has_"):
        condition = name.removeprefix("has_").replace("_", " ")
        return f"existing {condition}"
    return name.replace("_", " ")


def _patient_has(name: str, value: float) -> bool:
    """True when this feature is something the patient actually has."""
    if name in _SKIP_AS_REASON:
        return False
    if name.startswith("has_"):
        return float(value) >= 1.0 - 1e-9
    if name in _NUMERIC_FEATURES:
        return float(value) > 0.0
    return float(value) >= 0.5


def _fallback_reasons(
    feature_list: list[str], row: np.ndarray, importances: np.ndarray
) -> list[str]:
    """Present symptoms only, strongest feature_importances_ first."""
    ranked: list[tuple[float, str]] = []
    for index, name in enumerate(feature_list):
        if name in _CONTEXT_FEATURES:
            continue
        if not _patient_has(name, row[0, index]):
            continue
        label = _readable_name(name, row[0, index])
        if not label:
            continue
        ranked.append((float(importances[index]), label))
    ranked.sort(key=lambda item: (-item[0], item[1]))
    return [label for _, label in ranked[:_TOP_N]]


def _reasons_from_contributions(
    feature_list: list[str],
    row: np.ndarray,
    contributions: np.ndarray,
    importances: np.ndarray,
) -> list[str]:
    """Top positive SHAP features the patient has, else importance fallback."""
    ranked: list[tuple[float, str]] = []
    for index, name in enumerate(feature_list):
        if not _patient_has(name, row[0, index]):
            continue
        contribution = float(contributions[index])
        if contribution <= 0.0:
            continue
        label = _readable_name(name, row[0, index])
        if not label:
            continue
        ranked.append((contribution, label))
    ranked.sort(key=lambda item: (-item[0], item[1]))

    reasons: list[str] = []
    seen: set[str] = set()
    for _, label in ranked:
        if label in seen:
            continue
        seen.add(label)
        reasons.append(label)
        if len(reasons) == _TOP_N:
            break
    if reasons:
        return reasons
    return _fallback_reasons(feature_list, row, importances)


def reason_sentence(lead: str, reasons: list[str]) -> str:
    """'Severe because of chest pain, intensity 9/10 and age 62.'"""
    if not reasons:
        return f"{lead} based on the overall pattern."
    if len(reasons) == 1:
        body = reasons[0]
    elif len(reasons) == 2:
        body = f"{reasons[0]} and {reasons[1]}"
    else:
        body = ", ".join(reasons[:-1]) + " and " + reasons[-1]
    return f"{lead} because of {body}."


def _model_importances(model, n_features: int) -> np.ndarray:
    """Feature importances when available (RF/DT); zeros for NB / MultiOutput."""
    if hasattr(model, "feature_importances_"):
        return np.asarray(model.feature_importances_, dtype=float)
    return np.zeros(n_features, dtype=float)


def explain_severity(x_row: np.ndarray, predicted_label: str) -> list[str]:
    """Top 3 reasons for the predicted severity class."""
    bundle = _bundle()
    model = bundle["severity_model"]
    feature_list = list(bundle["feature_list"])
    row = _as_row(x_row)
    importances = _model_importances(model, len(feature_list))

    try:
        classes = [str(label) for label in model.classes_]
        class_index = classes.index(str(predicted_label))
        matrix = _shap_matrix(model, row, which="severity")
        contributions = _output_vector(matrix, class_index)
    except Exception:
        return _fallback_reasons(feature_list, row, importances)

    return _reasons_from_contributions(
        feature_list, row, contributions, importances
    )


def _test_index(test_name: str, test_list: list[str]) -> int:
    if test_name in test_list:
        return test_list.index(test_name)
    column = "test_" + str(test_name).strip().replace(" ", "_")
    if column in test_list:
        return test_list.index(column)
    raise ValueError(f"Unknown test: {test_name}")


def _class_one_index(tests_model, test_index: int, n_shap_outputs: int) -> int:
    """Column of P(test = 1) inside the flattened SHAP output."""
    n_outputs = int(tests_model.n_outputs_)
    n_classes = int(tests_model.estimators_[0].tree_.value.shape[2])
    if n_shap_outputs == n_outputs:
        return test_index
    if n_shap_outputs != n_outputs * n_classes:
        raise ValueError(
            f"Unexpected tests SHAP width {n_shap_outputs} "
            f"for {n_outputs} outputs x {n_classes} classes"
        )
    classes = [int(label) for label in tests_model.classes_[test_index]]
    class_pos = classes.index(1) if 1 in classes else len(classes) - 1
    return test_index * n_classes + class_pos


def explain_test(x_row: np.ndarray, test_name: str) -> list[str]:
    """Top 3 reasons for recommending this test (class 1)."""
    bundle = _bundle()
    model = bundle["tests_model"]
    feature_list = list(bundle["feature_list"])
    test_list = list(bundle["test_list"])
    row = _as_row(x_row)
    importances = _model_importances(model, len(feature_list))
    test_index = _test_index(test_name, test_list)

    try:
        matrix = _shap_matrix(model, row, which="tests")
        width = int(matrix.shape[-1])
        output_index = _class_one_index(model, test_index, width)
        contributions = _output_vector(matrix, output_index)
    except Exception:
        return _fallback_reasons(feature_list, row, importances)

    return _reasons_from_contributions(
        feature_list, row, contributions, importances
    )


def severity_shap_explanation(x_row: np.ndarray, predicted_label: str):
    """
    shap.Explanation for the predicted severity class of one patient.
    Used by the notebook bar chart. Raises if SHAP fails.
    """
    bundle = _bundle()
    model = bundle["severity_model"]
    feature_list = list(bundle["feature_list"])
    row = _as_row(x_row)
    classes = [str(label) for label in model.classes_]
    class_index = classes.index(str(predicted_label))
    explainer = _explainer(model, "severity_id", "severity_explainer")
    matrix = _shap_matrix(model, row, which="severity")
    contributions = _output_vector(matrix, class_index)

    expected = explainer.expected_value
    if isinstance(expected, (list, tuple, np.ndarray)):
        base_value = float(np.asarray(expected).reshape(-1)[class_index])
    else:
        base_value = float(expected)

    # Chart labels stay as feature names. The value is drawn beside the bar,
    # so "existing diabetes" would be wrong when has_diabetes is 0.
    names = [name.replace("_", " ") for name in feature_list]

    return shap.Explanation(
        values=contributions,
        base_values=base_value,
        data=row[0],
        feature_names=names,
    )
