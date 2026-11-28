"""
Fixed case checks for predict() — before/after augmentation fix.

Uses real symptom names from data/processed/clean_dataset.csv.
"""

from __future__ import annotations

import sys
import time
from pathlib import Path

import pandas as pd

from src.config import CLEAN_DATASET_CSV, REPORTS_DIR
from src.prepare_data import normalize_symptom_name
from src.predict import predict

# Fixed demographics so before/after comparisons stay fair
_DEFAULT_DEMOGRAPHICS = {
    "age": 30,
    "gender": "Male",
    "duration_days": 5,
    "intensity": 7,
    "frequency": 1,
    "has_diabetes": 0,
    "has_hypertension": 0,
    "has_asthma": 0,
}


def _symptoms_from_clean_row(row: pd.Series) -> list[str]:
    symptoms: list[str] = []
    for column_name in row.index:
        if not str(column_name).startswith("Symptom_"):
            continue
        raw_value = row[column_name]
        if pd.isna(raw_value):
            continue
        text = str(raw_value).strip()
        if not text or text.lower() == "nan":
            continue
        symptoms.append(normalize_symptom_name(text))
    # preserve order, drop duplicates
    seen: set[str] = set()
    ordered: list[str] = []
    for name in symptoms:
        if name not in seen:
            seen.add(name)
            ordered.append(name)
    return ordered


def _first_disease_row(clean: pd.DataFrame, disease_name: str) -> pd.Series:
    matches = clean[clean["Disease"].astype(str).str.strip() == disease_name]
    if matches.empty:
        raise ValueError(f"No rows found for disease: {disease_name}")
    return matches.iloc[0]


def _payload(symptoms: list[str], **overrides) -> dict:
    payload = {**_DEFAULT_DEMOGRAPHICS, "symptoms": list(symptoms)}
    payload.update(overrides)
    return payload


def build_cases(clean: pd.DataFrame) -> list[tuple[str, dict]]:
    """Six fixed evaluation cases."""
    dengue_row = _first_disease_row(clean, "Dengue")
    dengue_all = _symptoms_from_clean_row(dengue_row)

    cold_row = _first_disease_row(clean, "Common Cold")
    cold_symptoms = _symptoms_from_clean_row(cold_row)[:4]

    heart_row = _first_disease_row(clean, "Heart attack")
    heart_symptoms = _symptoms_from_clean_row(heart_row)[:4]

    malaria_row = _first_disease_row(clean, "Malaria")
    malaria_symptoms = _symptoms_from_clean_row(malaria_row)[:4]

    typhoid_row = _first_disease_row(clean, "Typhoid")
    typhoid_symptoms = _symptoms_from_clean_row(typhoid_row)[:4]

    return [
        (
            "a) Dengue ALL symptoms (first clean row)",
            _payload(dengue_all, intensity=8, duration_days=4),
        ),
        (
            "b) Dengue 5 typical symptoms",
            _payload(
                [
                    "high_fever",
                    "headache",
                    "joint_pain",
                    "pain_behind_the_eyes",
                    "skin_rash",
                ],
                intensity=8,
                duration_days=4,
            ),
        ),
        (
            "c) Common Cold 3-4 symptoms",
            _payload(cold_symptoms, intensity=3, duration_days=3),
        ),
        (
            "d) Heart attack 3-4 symptoms",
            _payload(
                heart_symptoms,
                age=55,
                intensity=9,
                duration_days=1,
                has_hypertension=1,
            ),
        ),
        (
            "e) Malaria 4 symptoms",
            _payload(malaria_symptoms, intensity=8, duration_days=5),
        ),
        (
            "f) Typhoid 4 symptoms",
            _payload(typhoid_symptoms, intensity=7, duration_days=7),
        ),
    ]


def _format_tests(items: list[dict], key: str = "confidence") -> str:
    if not items:
        return "(none)"
    parts = []
    for item in items:
        score = item.get(key, item.get("probability", item.get("confidence")))
        parts.append(f"{item['test']}={float(score):.3f}")
    return "; ".join(parts)


def run_checks(*, force_reload: bool = True) -> str:
    """Run all cases and return the full printed report as a string."""
    clean = pd.read_csv(CLEAN_DATASET_CSV)
    cases = build_cases(clean)

    lines: list[str] = []
    lines.append("=" * 70)
    lines.append("CHECK CASES")
    lines.append("=" * 70)

    for title, payload in cases:
        started = time.perf_counter()
        result = predict(payload, force_reload=force_reload)
        elapsed = time.perf_counter() - started
        force_reload = False  # only reload once

        lines.append("")
        lines.append("-" * 70)
        lines.append(title)
        lines.append(f"symptoms ({len(payload['symptoms'])}): {payload['symptoms']}")
        lines.append(
            f"severity: {result['severity']}  "
            f"confidence: {result['severity_confidence']:.4f}  "
            f"threshold: {result['test_threshold']}"
        )
        lines.append(f"probs: {result['severity_probabilities']}")
        lines.append(f"severity_explanation: {result['severity_explanation']}")
        lines.append(f"predict_seconds: {elapsed:.3f}")
        lines.append(
            "recommended: "
            + _format_tests(result["recommended_tests"], key="confidence")
        )
        lines.append("recommended detail:")
        if not result["recommended_tests"]:
            lines.append("  (none)")
        for item in result["recommended_tests"]:
            lines.append(
                f"  - {item['test']} | {item['priority']} | "
                f"p={item['probability']:.3f} | {item['explanation']}"
            )
        lines.append("consider_tests:")
        if not result["consider_tests"]:
            lines.append("  (none)")
        for item in result["consider_tests"]:
            lines.append(
                f"  - {item['name']} | {item['priority']} | "
                f"p={item['probability']:.3f} | {item['explanation']}"
            )
        lines.append(
            "top_tests: " + _format_tests(result["top_tests"], key="probability")
        )
        if result["warnings"]:
            lines.append("warnings: " + " | ".join(result["warnings"]))
        else:
            lines.append("warnings: (none)")

    lines.append("")
    lines.append("Done.")
    report = "\n".join(lines) + "\n"
    print(report, end="")
    return report


def save_report(report: str, output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(report, encoding="utf-8")
    print(f"Saved -> {output_path}")


if __name__ == "__main__":
    out_name = "check_before.txt"
    if len(sys.argv) > 1:
        out_name = sys.argv[1]
    report_text = run_checks(force_reload=True)
    save_report(report_text, REPORTS_DIR / out_name)
