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
        "model_name",
        "version",
        "feature_list",
        "test_list",
    }
    missing = required - set(bundle.keys())
    if missing:
        raise ValueError(f"Model bundle missing keys: {sorted(missing)}")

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


def _to_is_female(value: Any) -> int:
    """Normalize gender-like input to is_female (1=Female, 0=Male)."""
    if isinstance(value, (int, float, np.integer, np.floating)):
        # Ambiguous numeric: treat as is_female if 0/1 from is_female key,
        # or as training gender (1=Male) when coming from gender — handled by caller.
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
    # Numeric gender follows training convention (1=Male, 0=Female)
    if isinstance(raw, (int, float, np.integer, np.floating)):
        gender_male = int(raw)
        if has_gender:
            return {"gender": float(gender_male)}
        return {"is_female": float(1 - gender_male)}

    is_female = _to_is_female(raw)
    if has_gender:
        return {"gender": float(1 - is_female)}
    return {"is_female": float(is_female)}


def _symptom_flags(payload: dict[str, Any], feature_list: list[str]) -> dict[str, float]:
    """Build 0/1 flags for symptom features from list or dict."""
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
    flags = {name: 0.0 for name in symptom_features}

    raw_symptoms = payload.get("symptoms", [])
    if isinstance(raw_symptoms, dict):
        for name, value in raw_symptoms.items():
            key = str(name).strip().lower().replace(" ", "_")
            if key in flags:
                flags[key] = float(int(value))
    elif isinstance(raw_symptoms, (list, tuple, set)):
        for name in raw_symptoms:
            key = str(name).strip().lower().replace(" ", "_")
            if key in flags:
                flags[key] = 1.0
    else:
        raise ValueError("payload['symptoms'] must be a list or dict")

    for name in symptom_features:
        if name in payload:
            flags[name] = float(int(payload[name]))

    return flags


def build_feature_vector(
    payload: dict[str, Any], feature_list: list[str]
) -> np.ndarray:
    """Convert a user payload into a 1 x n_features numpy array."""
    values: dict[str, float] = {name: 0.0 for name in feature_list}
    values.update(_symptom_flags(payload, feature_list))

    for key in _DEMOGRAPHIC_KEYS:
        if key in feature_list:
            if key not in payload:
                raise ValueError(f"Missing required field: {key}")
            values[key] = float(payload[key])

    values.update(_encode_gender_features(payload, feature_list))
    return np.array([[values[name] for name in feature_list]], dtype=float)


def _severity_confidence(severity_model, x_row: np.ndarray, label: str) -> tuple[float, dict[str, float]]:
    """Return (confidence for predicted label, all class probabilities)."""
    if not hasattr(severity_model, "predict_proba"):
        return 1.0, {label: 1.0}

    probabilities = severity_model.predict_proba(x_row)[0]
    classes = [str(c) for c in severity_model.classes_]
    proba_map = {
        classes[i]: float(probabilities[i]) for i in range(len(classes))
    }
    return float(proba_map.get(label, 0.0)), proba_map


def _test_confidences(tests_model, x_row: np.ndarray, test_list: list[str]) -> list[float]:
    """Positive-class probability per test column."""
    if not hasattr(tests_model, "predict_proba"):
        preds = tests_model.predict(x_row)[0]
        return [float(v) for v in preds]

    proba_output = tests_model.predict_proba(x_row)
    confidences: list[float] = []

    # Multi-output / MultiOutputClassifier: list of (n_samples, n_classes) arrays
    if isinstance(proba_output, list):
        for class_proba in proba_output:
            row = class_proba[0]
            if len(row) == 1:
                # Only one class seen in training for that label
                confidences.append(float(row[0]))
            else:
                # class order is usually [0, 1]
                confidences.append(float(row[-1]))
        return confidences

    # Single multi-label matrix (rare)
    row = proba_output[0]
    if len(row) == len(test_list):
        return [float(v) for v in row]
    raise ValueError("Unexpected predict_proba shape from tests_model")


def predict(
    payload: dict[str, Any],
    *,
    model_path=BEST_MODEL_PATH,
    min_test_confidence: float = TEST_CONFIDENCE_MIN,
) -> dict[str, Any]:
    """
    Predict severity and recommended tests for one patient payload.

    Returns dict with severity, confidence, probabilities, and tests list.
    """
    bundle = load_model(model_path)
    feature_list: list[str] = list(bundle["feature_list"])
    test_list: list[str] = list(bundle["test_list"])
    severity_model = bundle["severity_model"]
    tests_model = bundle["tests_model"]
    display_names = _load_test_display_names()

    x_row = build_feature_vector(payload, feature_list)

    severity_label = str(severity_model.predict(x_row)[0])
    severity_conf, severity_proba = _severity_confidence(
        severity_model, x_row, severity_label
    )

    test_pred = tests_model.predict(x_row)[0]
    test_conf = _test_confidences(tests_model, x_row, test_list)

    recommended: list[dict[str, Any]] = []
    for index, column_name in enumerate(test_list):
        confidence = float(test_conf[index])
        predicted_positive = int(test_pred[index]) == 1
        if predicted_positive or confidence >= min_test_confidence:
            recommended.append(
                {
                    "test": display_names.get(
                        column_name, column_name.removeprefix("test_").replace("_", " ")
                    ),
                    "column": column_name,
                    "confidence": round(confidence, 4),
                    "predicted": predicted_positive,
                }
            )

    recommended.sort(key=lambda item: item["confidence"], reverse=True)

    return {
        "severity": severity_label,
        "severity_confidence": round(severity_conf, 4),
        "severity_probabilities": {
            key: round(value, 4) for key, value in severity_proba.items()
        },
        "recommended_tests": recommended,
        "model_name": bundle["model_name"],
        "version": bundle["version"],
    }


def _print_result(title: str, result: dict[str, Any]) -> None:
    print("\n" + "=" * 60)
    print(title)
    print("=" * 60)
    print(f"Severity:     {result['severity']}  ({result['severity_confidence']:.2%})")
    print(f"Probabilities:{result['severity_probabilities']}")
    print(f"Model:        {result['model_name']} ({result['version']})")
    print(f"Tests ({len(result['recommended_tests'])}):")
    for item in result["recommended_tests"]:
        flag = "Y" if item["predicted"] else "~"
        print(f"  [{flag}] {item['test']:<35}  conf={item['confidence']:.3f}")


def demo() -> None:
    """Run a few hard-coded example predictions (smoke test)."""
    examples = [
        (
            "Example A — high fever / HIV-like profile",
            {
                "symptoms": [
                    "high_fever",
                    "muscle_wasting",
                    "patches_in_throat",
                    "extra_marital_contacts",
                ],
                "age": 28,
                "gender": "Female",
                "duration_days": 180,
                "intensity": 9,
                "frequency": 0,
                "has_diabetes": 0,
                "has_hypertension": 0,
                "has_asthma": 0,
            },
        ),
        (
            "Example B — mild short cough",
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
            "Example C — chest pain / cardiac-like",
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
        result = predict(payload)
        _print_result(title, result)
    print("\nDone.")


if __name__ == "__main__":
    demo()
