"""
Load best_model.joblib and predict severity + recommended tests.

Expected payload keys:
  symptoms: list[str] of active symptom feature names
            OR dict[str, 0|1]
  age, duration_days, intensity, frequency (numeric)
  gender: 0/1, or "Male"/"Female" / "M"/"F"
            (training uses 1=Male, 0=Female; or is_female if in feature_list)
  has_diabetes, has_hypertension, has_asthma: 0/1
"""

from __future__ import annotations

from typing import Any

import joblib
import numpy as np
import pandas as pd

from src.config import BEST_MODEL_PATH, TESTS_CSV, TEST_CONFIDENCE_MIN

# Step 7 display bands. The model cutoff stays the saved tests_threshold.
_PRIORITY_RECOMMENDED_MIN = 0.8
_CONSIDER_PROBABILITY_MIN = 0.2

_DEMOGRAPHIC_KEYS = (
    "age",
    "duration_days",
    "intensity",
    "frequency",
    "has_diabetes",
    "has_hypertension",
    "has_asthma",
)

_bundle_cache: dict[str, Any] | None = None
_test_catalogue_cache: dict[str, str] | None = None


def _py(value: Any) -> Any:
    """Convert numpy / nested values to plain Python types."""
    if isinstance(value, dict):
        return {str(k): _py(v) for k, v in value.items()}
    if isinstance(value, (list, tuple)):
        return [_py(v) for v in value]
    if isinstance(value, (np.bool_,)):
        return bool(value)
    if isinstance(value, (np.integer,)):
        return int(value)
    if isinstance(value, (np.floating,)):
        return float(value)
    if isinstance(value, np.ndarray):
        return _py(value.tolist())
    return value


def load_model(model_path=BEST_MODEL_PATH, *, force_reload: bool = False) -> dict[str, Any]:
    """Load and cache the saved model bundle."""
    global _bundle_cache
    if _bundle_cache is not None and not force_reload:
        return _bundle_cache

    if not model_path.exists():
        raise FileNotFoundError(
            f"Model not found at {model_path}. Run: python -m src.train"
        )

    bundle = joblib.load(model_path)
    required = {
        "severity_model",
        "tests_model",
        "version",
        "feature_list",
        "test_list",
    }
    missing = required - set(bundle.keys())
    if missing:
        raise ValueError(f"Model bundle missing keys: {sorted(missing)}")

    # Normalize naming for v1 (single model_name) and v2 (per-task names)
    if "severity_model_name" not in bundle:
        bundle["severity_model_name"] = bundle.get("model_name", "unknown")
    if "tests_model_name" not in bundle:
        bundle["tests_model_name"] = bundle.get("model_name", "unknown")
    if "tests_threshold" in bundle and "threshold" not in bundle:
        bundle["threshold"] = bundle["tests_threshold"]
    if "threshold" not in bundle and "test_threshold" in bundle:
        bundle["threshold"] = bundle["test_threshold"]

    _bundle_cache = bundle
    return bundle


def _load_test_display_names() -> dict[str, str]:
    """Map test_* column -> human TestName from tests.csv."""
    global _test_catalogue_cache
    if _test_catalogue_cache is not None:
        return _test_catalogue_cache

    catalogue = pd.read_csv(TESTS_CSV)
    mapping: dict[str, str] = {}
    for raw_name in catalogue["TestName"].tolist():
        name = str(raw_name).strip()
        column = f"test_{name.replace(' ', '_')}"
        mapping[column] = name
    _test_catalogue_cache = mapping
    return mapping


def _normalize_symptom_token(raw_name: Any) -> str:
    text = str(raw_name).strip().lower().replace(" ", "_")
    while "__" in text:
        text = text.replace("__", "_")
    return text


def _to_is_female(value: Any) -> int:
    """Normalize gender-like text to is_female (1=Female, 0=Male)."""
    if isinstance(value, (int, float, np.integer, np.floating)):
        return int(value)

    text = str(value).strip().lower()
    if text in {"female", "f", "woman"}:
        return 1
    if text in {"male", "m", "man"}:
        return 0
    raise ValueError(f"Unsupported gender value: {value!r}")


def _encode_gender_features(
    payload: dict[str, Any], feature_list: list[str]
) -> dict[str, float]:
    """
    Training uses gender: 1=Male, 0=Female.
    If feature_list has is_female instead, use 1=Female, 0=Male.
    """
    has_gender = "gender" in feature_list
    has_is_female = "is_female" in feature_list
    if not has_gender and not has_is_female:
        return {}

    if "is_female" in payload and has_is_female:
        return {"is_female": float(int(payload["is_female"]))}

    if "gender" not in payload:
        raise ValueError("Missing required field: gender (or is_female)")

    raw = payload["gender"]
    if isinstance(raw, (int, float, np.integer, np.floating)):
        gender_male = int(raw)
        if has_gender:
            return {"gender": float(gender_male)}
        return {"is_female": float(1 - gender_male)}

    is_female = _to_is_female(raw)
    if has_gender:
        return {"gender": float(1 - is_female)}
    return {"is_female": float(is_female)}


def _collect_requested_symptoms(payload: dict[str, Any]) -> list[str]:
    """All symptom tokens the caller mentioned (may include unknowns)."""
    requested: list[str] = []
    raw_symptoms = payload.get("symptoms", [])
    if isinstance(raw_symptoms, dict):
        for name, value in raw_symptoms.items():
            if int(value):
                requested.append(_normalize_symptom_token(name))
    elif isinstance(raw_symptoms, (list, tuple, set)):
        for name in raw_symptoms:
            requested.append(_normalize_symptom_token(name))
    elif raw_symptoms is not None:
        raise ValueError("payload['symptoms'] must be a list or dict")
    return requested


def _symptom_flags(
    payload: dict[str, Any], feature_list: list[str]
) -> tuple[dict[str, float], list[str]]:
    """Build 0/1 flags and list of unknown symptom names."""
    non_symptom = {
        "age",
        "gender",
        "is_female",
        "duration_days",
        "intensity",
        "frequency",
        "has_diabetes",
        "has_hypertension",
        "has_asthma",
        "symptoms",
    }
    symptom_features = [name for name in feature_list if name not in non_symptom]
    known = set(symptom_features)
    flags = {name: 0.0 for name in symptom_features}

    requested = _collect_requested_symptoms(payload)
    unknown = sorted({name for name in requested if name and name not in known})

    for name in requested:
        if name in flags:
            flags[name] = 1.0

    for name in symptom_features:
        if name in payload:
            flags[name] = float(int(payload[name]))

    return flags, unknown


def build_feature_vector(
    payload: dict[str, Any], feature_list: list[str]
) -> tuple[np.ndarray, list[str]]:
    """Convert a user payload into a 1 x n_features array + unknown symptoms."""
    values: dict[str, float] = {name: 0.0 for name in feature_list}
    flags, unknown = _symptom_flags(payload, feature_list)
    values.update(flags)

    for key in _DEMOGRAPHIC_KEYS:
        if key in feature_list:
            if key not in payload:
                raise ValueError(f"Missing required field: {key}")
            values[key] = float(payload[key])

    values.update(_encode_gender_features(payload, feature_list))
    x_row = np.array([[values[name] for name in feature_list]], dtype=float)
    return x_row, unknown


def _severity_confidence(
    severity_model, x_row: np.ndarray, label: str
) -> tuple[float, dict[str, float]]:
    """Return (confidence for predicted label, all class probabilities)."""
    if not hasattr(severity_model, "predict_proba"):
        return 1.0, {label: 1.0}

    probabilities = severity_model.predict_proba(x_row)[0]
    classes = [str(c) for c in severity_model.classes_]
    proba_map = {
        classes[i]: float(probabilities[i]) for i in range(len(classes))
    }
    return float(proba_map.get(label, 0.0)), proba_map


def _test_confidences(
    tests_model, x_row: np.ndarray, test_list: list[str]
) -> list[float]:
    """Positive-class probability per test column."""
    if not hasattr(tests_model, "predict_proba"):
        preds = tests_model.predict(x_row)[0]
        return [float(v) for v in preds]

    proba_output = tests_model.predict_proba(x_row)
    confidences: list[float] = []

    if isinstance(proba_output, list):
        for class_proba in proba_output:
            row = class_proba[0]
            if len(row) == 1:
                confidences.append(float(row[0]))
            else:
                confidences.append(float(row[-1]))
        if len(confidences) != len(test_list):
            raise ValueError(
                f"Expected {len(test_list)} test probs, got {len(confidences)}"
            )
        return confidences

    row = proba_output[0]
    if len(row) == len(test_list):
        return [float(v) for v in row]
    raise ValueError("Unexpected predict_proba shape from tests_model")


def _resolve_threshold(
    bundle: dict[str, Any], override: float | None
) -> float:
    if override is not None:
        return float(override)
    if "tests_threshold" in bundle:
        return float(bundle["tests_threshold"])
    if "threshold" in bundle:
        return float(bundle["threshold"])
    if "test_threshold" in bundle:
        return float(bundle["test_threshold"])
    return float(TEST_CONFIDENCE_MIN)


def _priority_label(probability: float, tests_threshold: float) -> str:
    """Recommended at >= 0.8, Likely needed at the saved tests cutoff."""
    if probability >= _PRIORITY_RECOMMENDED_MIN:
        return "Recommended"
    if probability >= tests_threshold:
        return "Likely needed"
    return "Consider"


def _severity_from_probabilities(
    proba_map: dict[str, float], t_severe: float | None
) -> str:
    """
    v3 rule: P(Severe) >= t_severe -> Severe, else argmax of Mild vs Moderate.
    Older bundles without t_severe keep plain argmax over all classes.
    """
    if t_severe is None:
        return max(proba_map, key=proba_map.get)
    if float(proba_map.get("Severe", 0.0)) >= float(t_severe):
        return "Severe"
    mild = float(proba_map.get("Mild", 0.0))
    moderate = float(proba_map.get("Moderate", 0.0))
    if mild >= moderate:
        return "Mild"
    return "Moderate"


def predict(
    payload: dict[str, Any],
    *,
    model_path=BEST_MODEL_PATH,
    min_test_confidence: float | None = None,
    force_reload: bool = False,
) -> dict[str, Any]:
    """
    Predict severity and recommended tests for one patient payload.

    Returns plain-Python dict with severity, tests, top_tests, warnings,
    plus severity reasons and per-test priority / explanation.
    """
    bundle = load_model(model_path, force_reload=force_reload)
    feature_list: list[str] = list(bundle["feature_list"])
    test_list: list[str] = list(bundle["test_list"])
    severity_model = bundle["severity_model"]
    tests_model = bundle["tests_model"]
    display_names = _load_test_display_names()
    threshold = _resolve_threshold(bundle, min_test_confidence)

    x_row, unknown_symptoms = build_feature_vector(payload, feature_list)

    raw_label = str(severity_model.predict(x_row)[0])
    _, severity_proba = _severity_confidence(severity_model, x_row, raw_label)
    t_severe = bundle.get("t_severe")
    severity_label = _severity_from_probabilities(
        severity_proba, None if t_severe is None else float(t_severe)
    )
    severity_conf = float(severity_proba.get(severity_label, 0.0))

    test_conf = _test_confidences(tests_model, x_row, test_list)

    all_tests: list[dict[str, Any]] = []
    for index, column_name in enumerate(test_list):
        confidence = float(test_conf[index])
        display = display_names.get(
            column_name, column_name.removeprefix("test_").replace("_", " ")
        )
        all_tests.append(
            {
                "test": display,
                "column": column_name,
                "confidence": round(confidence, 4),
                "probability": round(confidence, 4),
                "predicted": bool(confidence >= threshold),
            }
        )

    all_tests.sort(key=lambda item: item["confidence"], reverse=True)
    above_cutoff = [item for item in all_tests if item["confidence"] >= threshold]
    top_tests = [
        {
            "test": item["test"],
            "column": item["column"],
            "probability": item["probability"],
        }
        for item in all_tests[:5]
    ]

    from src.explain import explain_severity, explain_test, reason_sentence

    severity_reasons = explain_severity(x_row, severity_label)
    severity_explanation = reason_sentence(severity_label, severity_reasons)

    recommended: list[dict[str, Any]] = []
    for item in above_cutoff:
        reasons = explain_test(x_row, item["column"])
        recommended.append(
            {
                **item,
                "priority": _priority_label(item["probability"], threshold),
                "reasons": reasons,
                "explanation": reason_sentence("Recommended", reasons),
            }
        )

    consider_tests: list[dict[str, Any]] = []
    for item in all_tests:
        probability = item["probability"]
        if probability < _CONSIDER_PROBABILITY_MIN or probability >= threshold:
            continue
        reasons = explain_test(x_row, item["column"])
        consider_tests.append(
            {
                "name": item["test"],
                "probability": probability,
                "priority": "Consider",
                "reasons": reasons,
                "explanation": reason_sentence("Consider", reasons),
            }
        )

    warnings: list[str] = []
    if unknown_symptoms:
        warnings.append(
            "Unknown symptoms ignored: " + ", ".join(unknown_symptoms)
        )

    result = {
        "severity": severity_label,
        "severity_confidence": round(float(severity_conf), 4),
        "severity_reasons": severity_reasons,
        "severity_explanation": severity_explanation,
        "severity_probabilities": {
            str(key): round(float(value), 4)
            for key, value in severity_proba.items()
        },
        "recommended_tests": recommended,
        "consider_tests": consider_tests,
        "top_tests": top_tests,
        "warnings": warnings,
        "test_threshold": float(threshold),
        "threshold": float(threshold),
        "tests_threshold": float(threshold),
        "t_severe": None if t_severe is None else float(t_severe),
        "severity_model": str(bundle["severity_model_name"]),
        "tests_model": str(bundle["tests_model_name"]),
        "version": str(bundle["version"]),
    }
    return _py(result)


def _print_result(title: str, result: dict[str, Any]) -> None:
    print("\n" + "=" * 60)
    print(title)
    print("=" * 60)
    print(f"Severity:     {result['severity']}  ({result['severity_confidence']:.2%})")
    print(f"Why:          {result.get('severity_explanation', '')}")
    print(f"Probabilities:{result['severity_probabilities']}")
    print(
        f"Threshold:    tests={result['threshold']}  "
        f"t_severe={result.get('t_severe')}"
    )
    print(
        f"Models:       severity={result['severity_model']}  "
        f"tests={result['tests_model']}  ({result['version']})"
    )
    if result["warnings"]:
        print("Warnings:")
        for warning in result["warnings"]:
            print(f"  - {warning}")
    print(f"Recommended ({len(result['recommended_tests'])}):")
    for item in result["recommended_tests"]:
        priority = item.get("priority", "")
        print(
            f"  - {item['test']:<35}  conf={item['confidence']:.3f}  "
            f"{priority}"
        )
        if item.get("explanation"):
            print(f"      {item['explanation']}")
    consider = result.get("consider_tests") or []
    print(f"Consider ({len(consider)}):")
    for item in consider:
        print(
            f"  - {item['name']:<35}  p={item['probability']:.3f}  "
            f"{item['priority']}"
        )
        print(f"      {item['explanation']}")
    print("Top 5 tests:")
    for item in result["top_tests"]:
        print(f"  - {item['test']:<35}  p={item['probability']:.3f}")


def demo() -> None:
    """Run a few hard-coded example predictions (smoke test)."""
    examples = [
        (
            "Example A - dengue-like (5 symptoms)",
            {
                "symptoms": [
                    "high_fever",
                    "headache",
                    "joint_pain",
                    "pain_behind_the_eyes",
                    "skin_rash",
                ],
                "age": 25,
                "gender": "Male",
                "duration_days": 4,
                "intensity": 8,
                "frequency": 1,
                "has_diabetes": 0,
                "has_hypertension": 0,
                "has_asthma": 0,
            },
        ),
        (
            "Example B - mild short cough",
            {
                "symptoms": ["cough", "continuous_sneezing"],
                "age": 22,
                "gender": "Male",
                "duration_days": 3,
                "intensity": 3,
                "frequency": 1,
                "has_diabetes": 0,
                "has_hypertension": 0,
                "has_asthma": 0,
            },
        ),
        (
            "Example C - chest pain / cardiac-like",
            {
                "symptoms": [
                    "chest_pain",
                    "breathlessness",
                    "sweating",
                    "vomiting",
                ],
                "age": 55,
                "gender": 1,
                "duration_days": 2,
                "intensity": 8,
                "frequency": 2,
                "has_diabetes": 1,
                "has_hypertension": 1,
                "has_asthma": 0,
            },
        ),
    ]

    print("PREDICT DEMO")
    print(f"Model path: {BEST_MODEL_PATH}")
    for title, payload in examples:
        result = predict(payload, force_reload=True)
        _print_result(title, result)
    print("\nDone.")


if __name__ == "__main__":
    demo()
