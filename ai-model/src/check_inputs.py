"""
Verify that age and chronic-condition flags reach the model.

Same heart-attack symptoms, two demographic profiles — severity
probabilities must differ.
"""

from __future__ import annotations

from src.predict import predict

_HEART_SYMPTOMS = [
    "chest_pain",
    "breathlessness",
    "sweating",
    "vomiting",
]


def _base_payload(**overrides) -> dict:
    payload = {
        "symptoms": list(_HEART_SYMPTOMS),
        "gender": "male",
        "duration_days": 1,
        "intensity": 9,
        "frequency": 1,
        "has_diabetes": 0,
        "has_hypertension": 0,
        "has_asthma": 0,
    }
    payload.update(overrides)
    return payload


def main() -> None:
    young = _base_payload(age=25)
    older = _base_payload(
        age=75,
        has_diabetes=1,
        has_hypertension=1,
        has_asthma=0,
    )

    print("Heart-attack symptoms:", _HEART_SYMPTOMS)
    print()

    result_young = predict(young)
    result_older = predict(older)

    print("--- age=25, no conditions ---")
    print(f"severity: {result_young['severity']} ({result_young['severity_confidence']})")
    print(f"probabilities: {result_young['severity_probabilities']}")
    print()

    print("--- age=75, hypertension+diabetes ---")
    print(f"severity: {result_older['severity']} ({result_older['severity_confidence']})")
    print(f"probabilities: {result_older['severity_probabilities']}")
    print()

    if (
        result_young["severity_probabilities"]
        == result_older["severity_probabilities"]
    ):
        raise SystemExit(
            "FAIL: severity probabilities are identical — age/conditions "
            "are not reaching the model."
        )

    print("OK: severity probabilities differ (age/conditions reach the model).")


if __name__ == "__main__":
    main()
