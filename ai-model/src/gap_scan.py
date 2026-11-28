"""
Gap scan — find High-priority Pakistani disease weaknesses of the current model.

Uses name_aliases.csv and symptom_synonyms.csv for matching.
Read-only on the model. Writes reports/gap_scan.txt.
"""

from __future__ import annotations

from collections import Counter, defaultdict
from pathlib import Path

import pandas as pd

from src.config import (
    CLEAN_DATASET_CSV,
    DISEASE_PROFILE_CSV,
    MAPPING_DIR,
    REPORTS_DIR,
    SYMPTOMS_LIST_PATH,
)
from src.prepare_data import normalize_symptom_name, symptom_column_names
from src.predict import (
    _load_test_display_names,
    _test_confidences,
    build_feature_vector,
    load_model,
    predict,
)

PAKISTAN_COMMON_DISEASES_CSV = MAPPING_DIR / "pakistan_common_diseases.csv"
NAME_ALIASES_CSV = MAPPING_DIR / "name_aliases.csv"
SYMPTOM_SYNONYMS_CSV = MAPPING_DIR / "symptom_synonyms.csv"
GENERIC_TESTS = frozenset({"CBC", "ESR", "CRP"})
RESULT_ORDER = {"MISS": 0, "PARTIAL": 1, "PASS": 2}


def _split_list(raw_value: object, separators: str = ";,") -> list[str]:
    if raw_value is None or (isinstance(raw_value, float) and pd.isna(raw_value)):
        return []
    text = str(raw_value).strip()
    if not text or text.lower() == "nan":
        return []
    for sep in separators[1:]:
        text = text.replace(sep, separators[0])
    return [part.strip() for part in text.split(separators[0]) if part.strip()]


def _norm_phrase(text: str) -> str:
    return " ".join(str(text).strip().lower().split())


def _load_feature_symptoms() -> list[str]:
    lines = SYMPTOMS_LIST_PATH.read_text(encoding="utf-8").strip().splitlines()
    return [line.strip() for line in lines if line.strip()]


def _load_profile_by_disease() -> dict[str, pd.Series]:
    profile = pd.read_csv(DISEASE_PROFILE_CSV)
    profile = profile.drop_duplicates(subset=["Disease"], keep="last")
    return {
        str(row["Disease"]).strip(): row for _, row in profile.iterrows()
    }


def _load_name_aliases(profile_by_disease: dict[str, pd.Series]) -> dict[str, str]:
    if not NAME_ALIASES_CSV.is_file():
        raise FileNotFoundError(f"Missing {NAME_ALIASES_CSV}")
    table = pd.read_csv(NAME_ALIASES_CSV)
    required = {"list_name", "model_disease"}
    if not required.issubset(table.columns):
        raise ValueError(
            f"{NAME_ALIASES_CSV.name} needs columns {sorted(required)}; "
            f"found {list(table.columns)}"
        )
    aliases: dict[str, str] = {}
    bad_targets: list[str] = []
    for _, row in table.iterrows():
        list_name = str(row["list_name"]).strip()
        model_disease = str(row["model_disease"]).strip()
        if model_disease not in profile_by_disease:
            bad_targets.append(f"{list_name} -> {model_disease}")
            continue
        aliases[list_name] = model_disease
        aliases[_norm_phrase(list_name)] = model_disease
    if bad_targets:
        raise ValueError(
            "name_aliases.csv model_disease not in disease_profile.csv:\n  - "
            + "\n  - ".join(bad_targets)
        )
    return aliases


def _load_symptom_synonyms(feature_set: set[str]) -> dict[str, list[str]]:
    """phrase (normalized) -> ordered unique feature list."""
    if not SYMPTOM_SYNONYMS_CSV.is_file():
        raise FileNotFoundError(f"Missing {SYMPTOM_SYNONYMS_CSV}")
    table = pd.read_csv(SYMPTOM_SYNONYMS_CSV)
    required = {"phrase", "feature"}
    if not required.issubset(table.columns):
        raise ValueError(
            f"{SYMPTOM_SYNONYMS_CSV.name} needs columns {sorted(required)}; "
            f"found {list(table.columns)}"
        )
    mapping: dict[str, list[str]] = defaultdict(list)
    invalid: list[str] = []
    for _, row in table.iterrows():
        phrase = _norm_phrase(str(row["phrase"]))
        feature = str(row["feature"]).strip()
        if feature not in feature_set:
            invalid.append(f"{phrase} -> {feature}")
            continue
        if feature not in mapping[phrase]:
            mapping[phrase].append(feature)
    if invalid:
        raise ValueError(
            "symptom_synonyms.csv feature not in symptoms.txt:\n  - "
            + "\n  - ".join(invalid)
        )
    return dict(mapping)


def _match_high_priority_diseases(
    pakistan: pd.DataFrame,
    profile_by_disease: dict[str, pd.Series],
    aliases: dict[str, str],
) -> tuple[list[tuple[str, str, pd.Series, pd.Series]], list[str]]:
    """
    Returns matched (list_name, model_disease, pakistan_row, profile_row)
    and unmatched list_names.
    """
    if "Priority" not in pakistan.columns:
        raise ValueError(
            f"{PAKISTAN_COMMON_DISEASES_CSV.name} missing column 'Priority'. "
            f"Found: {list(pakistan.columns)}"
        )
    if "Disease" not in pakistan.columns:
        raise ValueError(
            f"{PAKISTAN_COMMON_DISEASES_CSV.name} missing column 'Disease'. "
            f"Found: {list(pakistan.columns)}"
        )

    profile_lower = {name.lower(): name for name in profile_by_disease}
    high = pakistan[
        pakistan["Priority"].astype(str).str.strip().str.lower() == "high"
    ]
    matched: list[tuple[str, str, pd.Series, pd.Series]] = []
    unmatched: list[str] = []

    for _, row in high.iterrows():
        list_name = str(row["Disease"]).strip()
        model_disease: str | None = None

        if list_name in aliases:
            model_disease = aliases[list_name]
        elif _norm_phrase(list_name) in aliases:
            model_disease = aliases[_norm_phrase(list_name)]
        elif list_name in profile_by_disease:
            model_disease = list_name
        elif list_name.lower() in profile_lower:
            model_disease = profile_lower[list_name.lower()]

        if model_disease is None:
            unmatched.append(list_name)
            continue
        matched.append(
            (list_name, model_disease, row, profile_by_disease[model_disease])
        )

    return matched, unmatched


def _top_symptoms_for_disease(
    clean: pd.DataFrame, disease_name: str, top_n: int = 3
) -> list[str]:
    rows = clean[clean["Disease"].astype(str).str.strip() == disease_name]
    if rows.empty:
        rows = clean[
            clean["Disease"].astype(str).str.strip().str.lower()
            == disease_name.lower()
        ]
    counts: Counter[str] = Counter()
    for _, row in rows.iterrows():
        seen: set[str] = set()
        for column_name in symptom_column_names(clean):
            raw = row[column_name]
            if pd.isna(raw):
                continue
            text = str(raw).strip()
            if not text or text.lower() == "nan":
                continue
            name = normalize_symptom_name(text)
            if name and name not in seen:
                seen.add(name)
                counts[name] += 1
    return [name for name, _ in counts.most_common(top_n)]


def _map_common_symptoms(
    raw_common: object,
    feature_symptoms: list[str],
    synonyms: dict[str, list[str]],
) -> tuple[list[str], list[tuple[str, str]], list[str]]:
    """
    Map free-text common symptoms via symptom_synonyms.csv then exact normalize.

    Returns (mapped_features[:3], mapping_pairs, unmapped_raw).
    """
    feature_set = set(feature_symptoms)
    mapped: list[str] = []
    pairs: list[tuple[str, str]] = []
    unmapped: list[str] = []
    seen: set[str] = set()

    def _add(raw: str, feature: str) -> None:
        pairs.append((raw, feature))
        if feature not in seen:
            seen.add(feature)
            mapped.append(feature)

    for raw in _split_list(raw_common):
        key = _norm_phrase(raw)
        if key in synonyms:
            for feature in synonyms[key]:
                _add(raw, feature)
            continue

        normalised = normalize_symptom_name(raw)
        if normalised in feature_set:
            _add(raw, normalised)
            continue

        hits = [
            name
            for name in feature_symptoms
            if normalised == name or normalised in name or name in normalised
        ]
        if len(hits) == 1:
            _add(raw, hits[0])
            continue

        unmapped.append(raw)

    return mapped[:3], pairs, unmapped


def _key_tests(profile_row: pd.Series) -> list[str]:
    tests = _split_list(profile_row.get("Tests"), separators=";")
    non_generic = [name for name in tests if name not in GENERIC_TESTS]
    if non_generic:
        return non_generic
    return tests


def _demographics(profile_row: pd.Series) -> dict:
    age_min = int(profile_row["AgeMin"])
    age_max = int(profile_row["AgeMax"])
    age = (age_min + age_max) // 2
    gender_rule = str(profile_row["Gender"]).strip()
    if gender_rule == "Female-mostly":
        gender = "female"
    else:
        gender = "male"
    is_chronic = str(profile_row["Chronic"]).strip() == "Yes"
    duration_days = 30 if is_chronic else 3
    return {
        "age": age,
        "gender": gender,
        "duration_days": duration_days,
        "intensity": 6,
        "frequency": 1,
        "has_diabetes": 0,
        "has_hypertension": 0,
        "has_asthma": 0,
    }


def _key_test_probabilities(
    payload: dict, key_tests: list[str]
) -> dict[str, float]:
    bundle = load_model()
    x_row, _ = build_feature_vector(payload, list(bundle["feature_list"]))
    test_list = list(bundle["test_list"])
    confidences = _test_confidences(bundle["tests_model"], x_row, test_list)
    display_names = _load_test_display_names()
    name_to_prob: dict[str, float] = {}
    for index, column_name in enumerate(test_list):
        display = display_names.get(
            column_name,
            column_name.removeprefix("test_").replace("_", " "),
        )
        name_to_prob[display] = float(confidences[index])
    return {name: name_to_prob.get(name, 0.0) for name in key_tests}


def _classify(key_tests: list[str], result: dict) -> str:
    recommended = {
        str(item.get("test", "")).strip()
        for item in result.get("recommended_tests") or []
    }
    consider = {
        str(item.get("name", item.get("test", ""))).strip()
        for item in result.get("consider_tests") or []
    }
    combined = recommended | consider
    if not key_tests:
        return "PASS"
    if all(name in recommended for name in key_tests):
        return "PASS"
    if any(name in combined for name in key_tests):
        return "PARTIAL"
    return "MISS"


def run_gap_scan() -> str:
    if not PAKISTAN_COMMON_DISEASES_CSV.is_file():
        raise FileNotFoundError(
            f"Missing required file: {PAKISTAN_COMMON_DISEASES_CSV}"
        )

    pakistan = pd.read_csv(PAKISTAN_COMMON_DISEASES_CSV)
    common_col = None
    for candidate in ("Common symptoms", "Common Symptoms", "common_symptoms"):
        if candidate in pakistan.columns:
            common_col = candidate
            break
    if common_col is None:
        raise ValueError(
            f"{PAKISTAN_COMMON_DISEASES_CSV.name} missing 'Common symptoms' column. "
            f"Found: {list(pakistan.columns)}"
        )

    profile_by_disease = _load_profile_by_disease()
    feature_symptoms = _load_feature_symptoms()
    aliases = _load_name_aliases(profile_by_disease)
    synonyms = _load_symptom_synonyms(set(feature_symptoms))
    clean = pd.read_csv(CLEAN_DATASET_CSV)

    matched, unmatched = _match_high_priority_diseases(
        pakistan, profile_by_disease, aliases
    )

    lines: list[str] = []
    lines.append("=" * 100)
    lines.append("GAP SCAN — High-priority Pakistani diseases vs current model")
    lines.append("=" * 100)
    lines.append(f"Source:   {PAKISTAN_COMMON_DISEASES_CSV.name}")
    lines.append(f"Aliases:  {NAME_ALIASES_CSV.name}")
    lines.append(f"Synonyms: {SYMPTOM_SYNONYMS_CSV.name}")
    lines.append(f"High-priority matched: {len(matched)}")
    if unmatched:
        lines.append("Could NOT match to disease_profile (skipped):")
        for name in unmatched:
            lines.append(f"  - {name}")
    else:
        lines.append("All High-priority diseases matched disease_profile.")
    lines.append("")

    case_rows: list[dict] = []
    all_unmapped_phrases: list[str] = []
    force_reload = True

    for list_name, model_disease, pakistan_row, profile_row in matched:
        demo = _demographics(profile_row)
        key_tests = _key_tests(profile_row)
        top3 = _top_symptoms_for_disease(clean, model_disease, top_n=3)
        complaint, mapping_pairs, unmapped = _map_common_symptoms(
            pakistan_row.get(common_col), feature_symptoms, synonyms
        )
        all_unmapped_phrases.extend(unmapped)

        lines.append("-" * 100)
        lines.append(f"List name: {list_name}")
        lines.append(f"Model disease: {model_disease}")
        lines.append(f"  Profile tests: {profile_row.get('Tests')}")
        lines.append(f"  Key tests (non-generic preferred): {key_tests}")
        lines.append(f"  Demographics: {demo}")
        lines.append(f"  top3 symptoms: {top3}")
        lines.append("  complaint mapping (raw -> feature):")
        if mapping_pairs:
            for raw, feature in mapping_pairs:
                lines.append(f"    '{raw}' -> {feature}")
        else:
            lines.append("    (none mapped)")
        if unmapped:
            lines.append(
                "  common symptoms with NO matching feature: "
                + ", ".join(unmapped)
            )
        lines.append(f"  complaint symptoms used: {complaint}")

        for case_type, symptoms in (("top3", top3), ("complaint", complaint)):
            if len(symptoms) < 2:
                lines.append(
                    f"  SKIP {case_type}: need >= 2 symptoms, got {symptoms}"
                )
                case_rows.append(
                    {
                        "disease": model_disease,
                        "list_name": list_name,
                        "case_type": case_type,
                        "symptoms": symptoms,
                        "key_tests": key_tests,
                        "key_probs": {},
                        "recommended": [],
                        "result": "MISS",
                        "note": "too few symptoms",
                    }
                )
                continue

            payload = {**demo, "symptoms": list(symptoms)}
            result = predict(payload, force_reload=force_reload)
            force_reload = False
            key_probs = _key_test_probabilities(payload, key_tests)
            label = _classify(key_tests, result)
            recommended = [
                f"{item['test']}={item['probability']:.3f}"
                for item in (result.get("recommended_tests") or [])
            ]
            case_rows.append(
                {
                    "disease": model_disease,
                    "list_name": list_name,
                    "case_type": case_type,
                    "symptoms": symptoms,
                    "key_tests": key_tests,
                    "key_probs": key_probs,
                    "recommended": recommended,
                    "result": label,
                    "note": "",
                }
            )

    case_rows.sort(
        key=lambda row: (
            RESULT_ORDER.get(row["result"], 9),
            row["disease"],
            row["case_type"],
        )
    )

    lines.append("")
    lines.append("=" * 100)
    lines.append("RESULTS TABLE (MISS first, then PARTIAL, then PASS)")
    lines.append("=" * 100)

    for row in case_rows:
        key_bits = [
            f"{name}={row['key_probs'].get(name, 0.0):.3f}"
            for name in row["key_tests"]
        ]
        lines.append(
            f"[{row['result']}] {row['disease']} ({row['list_name']}) | {row['case_type']}"
        )
        lines.append(f"  symptoms: {row['symptoms']}")
        lines.append(
            f"  key tests: {'; '.join(key_bits) if key_bits else '(none)'}"
        )
        lines.append(
            "  recommended: "
            + (", ".join(row["recommended"]) if row["recommended"] else "(none)")
        )
        if row["note"]:
            lines.append(f"  note: {row['note']}")

    totals = Counter(row["result"] for row in case_rows)
    weak_diseases = sorted(
        {
            row["disease"]
            for row in case_rows
            if row["result"] in {"MISS", "PARTIAL"}
        }
    )
    unique_unmapped = sorted(set(all_unmapped_phrases))

    lines.append("")
    lines.append("=" * 100)
    lines.append("UNMAPPED COMMON-SYMPTOM PHRASES")
    lines.append("=" * 100)
    if unique_unmapped:
        for phrase in unique_unmapped:
            lines.append(f"  - {phrase}")
    else:
        lines.append("  (none)")

    lines.append("")
    lines.append("=" * 100)
    lines.append("TOTALS")
    lines.append("=" * 100)
    lines.append(f"Cases: {len(case_rows)}")
    lines.append(
        f"PASS={totals.get('PASS', 0)}  "
        f"PARTIAL={totals.get('PARTIAL', 0)}  "
        f"MISS={totals.get('MISS', 0)}"
    )
    lines.append(
        f"Diseases with MISS or PARTIAL ({len(weak_diseases)}):"
    )
    if weak_diseases:
        for name in weak_diseases:
            tags = sorted(
                {
                    f"{row['case_type']}={row['result']}"
                    for row in case_rows
                    if row["disease"] == name
                    and row["result"] in {"MISS", "PARTIAL"}
                }
            )
            lines.append(f"  - {name}: {', '.join(tags)}")
    else:
        lines.append("  (none)")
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
    text = run_gap_scan()
    save_report(text, REPORTS_DIR / "gap_scan.txt")
