"""
Smoke-check the 24 newly added diseases.

For each disease: take its first curated_dataset row, keep 3-4 symptoms,
predict, and report whether profile tests appear in recommended_tests.
"""

from __future__ import annotations

from pathlib import Path

import pandas as pd

from src.config import CURATED_DATASET_CSV, DISEASE_PROFILE_CSV, REPORTS_DIR
from src.prepare_data import normalize_symptom_name, symptom_column_names
from src.predict import predict

# The 24 diseases added in this expansion (exact disease_profile spelling).
NEW_DISEASES = [
    "Gastritis",
    "Gallstones (Cholecystitis)",
    "Appendicitis",
    "Acute pancreatitis",
    "Benign prostatic hyperplasia (BPH)",
    "Prostatitis",
    "Polycystic ovary syndrome (PCOS)",
    "Ovarian cyst",
    "Uterine fibroids",
    "Vaginal infection",
    "Pelvic inflammatory disease (PID)",
    "Mastitis",
    "Gout",
    "Sciatica",
    "Osteoporosis",
    "Eczema",
    "Skin abscess (Boil)",
    "Shingles",
    "Fungal nail infection",
    "Angina",
    "Heart failure",
    "Dental caries",
    "Tooth abscess",
    "Otitis externa",
]


def _symptoms_from_row(row: pd.Series, symptom_cols: list[str]) -> list[str]:
    symptoms: list[str] = []
    seen: set[str] = set()
    for column_name in symptom_cols:
        raw_value = row[column_name]
        if pd.isna(raw_value):
            continue
        text = str(raw_value).strip()
        if not text or text.lower() == "nan":
            continue
        name = normalize_symptom_name(text)
        if name not in seen:
            seen.add(name)
            symptoms.append(name)
    return symptoms


def _profile_tests(profile_row: pd.Series) -> list[str]:
    field = str(profile_row["Tests"]).strip()
    if not field or field.lower() == "nan":
        return []
    return [part.strip() for part in field.split(";") if part.strip()]


def _default_gender(gender_rule: str) -> str:
    rule = gender_rule.strip()
    if rule in ("Male", "Male-mostly"):
        return "Male"
    if rule in ("Female", "Female-mostly"):
        return "Female"
    return "Female" if "Female" in rule else "Male"


def run_check() -> str:
    curated = pd.read_csv(CURATED_DATASET_CSV)
    profile = pd.read_csv(DISEASE_PROFILE_CSV).drop_duplicates(
        subset=["Disease"], keep="last"
    )
    profile_by = {
        str(row["Disease"]).strip(): row for _, row in profile.iterrows()
    }
    symptom_cols = symptom_column_names(curated)

    lines: list[str] = []
    lines.append("New diseases check (first curated row, 3-4 symptoms)")
    lines.append("=" * 72)

    pass_count = 0
    fail_count = 0

    for disease_name in NEW_DISEASES:
        matches = curated[
            curated["Disease"].astype(str).str.strip() == disease_name
        ]
        if matches.empty:
            lines.append(f"\n{disease_name}: FAIL — no curated row")
            fail_count += 1
            continue
        if disease_name not in profile_by:
            lines.append(f"\n{disease_name}: FAIL — missing from disease_profile")
            fail_count += 1
            continue

        profile_row = profile_by[disease_name]
        expected_tests = _profile_tests(profile_row)
        all_symptoms = _symptoms_from_row(matches.iloc[0], symptom_cols)
        keep_n = 4 if len(all_symptoms) >= 4 else max(3, len(all_symptoms))
        symptoms = all_symptoms[:keep_n]

        age_min = int(profile_row["AgeMin"])
        age_max = int(profile_row["AgeMax"])
        age = int((age_min + age_max) // 2)
        gender = _default_gender(str(profile_row["Gender"]))

        payload = {
            "symptoms": symptoms,
            "age": age,
            "gender": gender,
            "duration_days": 5,
            "intensity": 6,
            "frequency": 1,
            "has_diabetes": 0,
            "has_hypertension": 0,
            "has_asthma": 0,
        }
        result = predict(payload, force_reload=False)
        recommended = [item["test"] for item in result["recommended_tests"]]
        top3 = result["top_tests"][:3]
        top3_names = [item["test"] for item in top3]

        hit = [name for name in expected_tests if name in recommended]
        missing = [name for name in expected_tests if name not in recommended]
        status = "PASS" if not missing else "FAIL"
        if status == "PASS":
            pass_count += 1
        else:
            fail_count += 1

        lines.append(f"\n{disease_name}: {status}")
        lines.append(f"  symptoms ({len(symptoms)}): {', '.join(symptoms)}")
        lines.append(f"  age={age} gender={gender}")
        lines.append(
            f"  severity={result['severity']} "
            f"({result.get('severity_confidence', result.get('confidence', '?'))})"
        )
        lines.append("  top-3 tests:")
        for item in top3:
            lines.append(
                f"    - {item['test']:<40} p={item['probability']:.3f}"
            )
        lines.append(f"  profile tests: {'; '.join(expected_tests)}")
        lines.append(f"  recommended:   {'; '.join(recommended) or '(none)'}")
        lines.append(f"  hit: {hit or '(none)'}  missing: {missing or '(none)'}")
        # also note if profile tests appear in top-3 even if below recommend threshold
        in_top3 = [name for name in expected_tests if name in top3_names]
        if missing and in_top3:
            lines.append(f"  note: missing from recommended but in top-3: {in_top3}")

    lines.append("\n" + "=" * 72)
    lines.append(f"Summary: {pass_count} PASS / {fail_count} FAIL  (of {len(NEW_DISEASES)})")
    return "\n".join(lines) + "\n"


def main() -> None:
    report_text = run_check()
    REPORTS_DIR.mkdir(parents=True, exist_ok=True)
    out_path = REPORTS_DIR / "new_diseases_check.txt"
    out_path.write_text(report_text, encoding="utf-8")
    print(report_text)
    print(f"Saved -> {out_path}")


if __name__ == "__main__":
    main()
