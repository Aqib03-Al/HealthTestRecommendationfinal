"""
Data preparation pipeline.

1) clean_raw_data()      - clean itachi CSVs -> clean_dataset.csv
2) validate_mapping()    - check disease_profile.csv + tests.csv
3) build_training_data() - one-hot, augment, synthetic features, severity, tests
"""

from __future__ import annotations

import json
from pathlib import Path

import numpy as np
import pandas as pd

from src.config import (
    AUGMENT_COPIES,
    CLEAN_DATASET_CSV,
    CONDITION_PROB,
    DATASET_CSV,
    DISEASE_PROFILE_CSV,
    DISEASES_LIST_PATH,
    DURATION_ACUTE_RANGE,
    DURATION_CHRONIC_RANGE,
    FEATURE_LIST_PATH,
    GENDER_MOSTLY_PROB,
    INTENSITY_RANGE_BY_SEVERITY,
    KEEP_SYMPTOM_MAX,
    KEEP_SYMPTOM_MIN,
    MIN_SYMPTOMS,
    PROCESSED_DIR,
    RANDOM_STATE,
    SEVERITY_AGE_OLD_MIN,
    SEVERITY_AGE_YOUNG_MAX,
    SEVERITY_BASE_POINTS,
    SEVERITY_CONDITION_POINTS_MAX,
    SEVERITY_DURATION_THRESHOLD_DAYS,
    SEVERITY_INTENSITY_HIGH,
    SEVERITY_INTENSITY_MID_MAX,
    SEVERITY_INTENSITY_MID_MIN,
    SEVERITY_LABEL_MILD_MAX,
    SEVERITY_LABEL_MODERATE_MAX,
    SEVERITY_POINTS_AGE,
    SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT,
    SEVERITY_POINTS_INTENSITY_HIGH,
    SEVERITY_POINTS_INTENSITY_MID,
    SEVERITY_POINTS_LONG_DURATION,
    SEVERITY_POINTS_PER_CONDITION,
    SEVERITY_SYMPTOM_WEIGHT_THRESHOLD,
    SYMPTOM_SEVERITY_CSV,
    SYMPTOMS_LIST_PATH,
    TEST_LIST_PATH,
    TEST_POSITIVE_WARN_MIN,
    TESTS_CSV,
    TRAINING_DATA_CSV,
)


# ===========================================================================
# Shared helpers
# ===========================================================================

def normalize_symptom_name(raw_name: object) -> str:
    """
    Strip spaces, lowercase, turn spaces into underscores,
    and collapse repeated underscores (e.g. ' skin__rash ' -> 'skin_rash').
    """
    text = str(raw_name).strip().lower().replace(" ", "_")
    while "__" in text:
        text = text.replace("__", "_")
    return text


def symptom_column_names(dataset: pd.DataFrame) -> list[str]:
    """Return Symptom_1, Symptom_2, ... column names in order."""
    return [
        column_name
        for column_name in dataset.columns
        if str(column_name).startswith("Symptom_")
    ]


def save_text_list(values: list[str], output_path: Path) -> None:
    """Write one value per line (UTF-8)."""
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text("\n".join(values) + "\n", encoding="utf-8")


def collect_unique_symptoms(dataset: pd.DataFrame) -> list[str]:
    """Sorted unique non-empty normalised symptom names from Symptom_* cells."""
    unique_symptoms: set[str] = set()
    for column_name in symptom_column_names(dataset):
        for raw_value in dataset[column_name].dropna():
            text = str(raw_value).strip()
            if not text or text.lower() == "nan":
                continue
            unique_symptoms.add(normalize_symptom_name(text))
    return sorted(unique_symptoms)


def find_symptoms_missing_severity(
    unique_symptoms: list[str],
    severity_table: pd.DataFrame,
) -> list[str]:
    """Symptoms present in the dataset but absent from Symptom-severity.csv."""
    severity_symptom_names = set(severity_table["Symptom"].tolist())
    return sorted(set(unique_symptoms) - severity_symptom_names)


def load_symptom_list() -> list[str]:
    """Load ordered symptom names from symptoms.txt."""
    lines = SYMPTOMS_LIST_PATH.read_text(encoding="utf-8").strip().splitlines()
    return [line.strip() for line in lines if line.strip()]


def test_column_name(test_name: str) -> str:
    """Build a stable test_* column name from a catalogue TestName."""
    safe_name = test_name.strip().replace(" ", "_")
    return f"test_{safe_name}"


def load_severity_weight_map() -> dict[str, int]:
    """Map normalised symptom name -> weight from Symptom-severity.csv."""
    severity_table = pd.read_csv(SYMPTOM_SEVERITY_CSV)
    severity_table["Symptom"] = severity_table["Symptom"].map(normalize_symptom_name)
    weight_map: dict[str, int] = {}
    for _, row in severity_table.iterrows():
        weight_map[str(row["Symptom"])] = int(row["weight"])
    return weight_map


# ===========================================================================
# Step 1 — clean raw data
# ===========================================================================

def clean_raw_data() -> pd.DataFrame:
    """
    Clean raw Kaggle CSVs and write processed outputs.

    Returns the cleaned unique-row DataFrame (with base_id).
    """
    print("=" * 60)
    print("CLEANING STEP - raw itachi dataset")
    print("=" * 60)

    raw_dataset = pd.read_csv(DATASET_CSV)
    severity_table = pd.read_csv(SYMPTOM_SEVERITY_CSV)

    rows_before = len(raw_dataset)
    print(f"\nLoaded: {DATASET_CSV.name}")
    print(f"Rows before cleaning: {rows_before}")
    print(f"Columns: {list(raw_dataset.columns)}")

    cleaned_dataset = raw_dataset.copy()
    cleaned_dataset["Disease"] = cleaned_dataset["Disease"].astype(str).str.strip()

    for column_name in symptom_column_names(cleaned_dataset):
        cleaned_dataset[column_name] = cleaned_dataset[column_name].apply(
            lambda cell: normalize_symptom_name(cell)
            if pd.notna(cell) and str(cell).strip() != ""
            else cell
        )

    severity_table = severity_table.copy()
    severity_table["Symptom"] = severity_table["Symptom"].map(normalize_symptom_name)

    cleaned_unique = cleaned_dataset.drop_duplicates().reset_index(drop=True)
    cleaned_unique.insert(0, "base_id", range(len(cleaned_unique)))

    rows_after = len(cleaned_unique)
    unique_diseases = sorted(cleaned_unique["Disease"].unique().tolist())
    unique_symptoms = collect_unique_symptoms(cleaned_unique)
    rows_per_disease = cleaned_unique["Disease"].value_counts()
    missing_severity_weights = find_symptoms_missing_severity(
        unique_symptoms, severity_table
    )

    PROCESSED_DIR.mkdir(parents=True, exist_ok=True)
    cleaned_unique.to_csv(CLEAN_DATASET_CSV, index=False)
    save_text_list(unique_diseases, DISEASES_LIST_PATH)
    save_text_list(unique_symptoms, SYMPTOMS_LIST_PATH)

    print("\n--- Summary ---")
    print(f"Rows before:              {rows_before}")
    print(f"Rows after (unique):      {rows_after}")
    print(f"Duplicates removed:       {rows_before - rows_after}")
    print(f"Number of diseases:       {len(unique_diseases)}")
    print(f"Number of symptoms:       {len(unique_symptoms)}")
    print(f"Rows per disease (min):   {int(rows_per_disease.min())}")
    print(f"Rows per disease (max):   {int(rows_per_disease.max())}")
    print(f"Symptoms missing weight:  {len(missing_severity_weights)}")
    if missing_severity_weights:
        for symptom_name in missing_severity_weights:
            print(f"  - {symptom_name}")
    else:
        print("  (none)")

    print("\n--- Saved ---")
    print(f"Clean dataset -> {CLEAN_DATASET_CSV}")
    print(f"Diseases      -> {DISEASES_LIST_PATH}")
    print(f"Symptoms      -> {SYMPTOMS_LIST_PATH}")
    print("\nDone.")

    return cleaned_unique


# ===========================================================================
# Step 2 — validate mapping files
# ===========================================================================

def validate_mapping() -> tuple[pd.DataFrame, pd.DataFrame]:
    """
    Ensure disease_profile.csv and tests.csv cover the clean dataset.

    - Every Disease in clean_dataset exists in disease_profile (exact match)
    - Every test listed in disease_profile exists in tests.csv
    - No empty required values

    Returns (disease_profile, tests_catalogue).
    Stops with a clear error if validation fails.
    """
    print("=" * 60)
    print("VALIDATE MAPPING")
    print("=" * 60)

    if not CLEAN_DATASET_CSV.is_file():
        raise FileNotFoundError(f"Missing clean dataset: {CLEAN_DATASET_CSV}")
    if not DISEASE_PROFILE_CSV.is_file():
        raise FileNotFoundError(f"Missing disease profile: {DISEASE_PROFILE_CSV}")
    if not TESTS_CSV.is_file():
        raise FileNotFoundError(f"Missing tests catalogue: {TESTS_CSV}")

    clean_dataset = pd.read_csv(CLEAN_DATASET_CSV)
    disease_profile = pd.read_csv(DISEASE_PROFILE_CSV)
    tests_catalogue = pd.read_csv(TESTS_CSV)

    required_profile_columns = [
        "Disease", "Tests", "BaseSeverity", "Gender", "AgeMin", "AgeMax", "Chronic",
    ]
    required_tests_columns = ["TestName", "Description"]

    errors: list[str] = []

    for column_name in required_profile_columns:
        if column_name not in disease_profile.columns:
            errors.append(f"disease_profile.csv missing column: {column_name}")
    for column_name in required_tests_columns:
        if column_name not in tests_catalogue.columns:
            errors.append(f"tests.csv missing column: {column_name}")

    if errors:
        raise ValueError("Mapping validation failed:\n  - " + "\n  - ".join(errors))

    # Empty values in required profile columns
    for column_name in required_profile_columns:
        empty_mask = disease_profile[column_name].isna() | (
            disease_profile[column_name].astype(str).str.strip() == ""
        )
        if empty_mask.any():
            bad_rows = disease_profile.loc[empty_mask].index.tolist()
            errors.append(
                f"Empty values in disease_profile['{column_name}'] at rows: {bad_rows}"
            )

    # Empty values in tests catalogue
    for column_name in required_tests_columns:
        empty_mask = tests_catalogue[column_name].isna() | (
            tests_catalogue[column_name].astype(str).str.strip() == ""
        )
        if empty_mask.any():
            bad_rows = tests_catalogue.loc[empty_mask].index.tolist()
            errors.append(
                f"Empty values in tests.csv['{column_name}'] at rows: {bad_rows}"
            )

    # Exact disease coverage
    clean_diseases = set(clean_dataset["Disease"].astype(str).str.strip().unique())
    profile_diseases = set(disease_profile["Disease"].astype(str).str.strip().unique())
    missing_in_profile = sorted(clean_diseases - profile_diseases)
    if missing_in_profile:
        errors.append(
            "Diseases in clean_dataset missing from disease_profile.csv:\n    - "
            + "\n    - ".join(missing_in_profile)
        )

    extra_in_profile = sorted(profile_diseases - clean_diseases)
    if extra_in_profile:
        print("Note: disease_profile has diseases not in clean_dataset (ignored):")
        for disease_name in extra_in_profile:
            print(f"  - {disease_name}")

    # Every test token must exist in tests.csv
    catalogue_test_names = set(
        tests_catalogue["TestName"].astype(str).str.strip().tolist()
    )
    unknown_tests: set[str] = set()
    empty_test_lists: list[str] = []
    for _, profile_row in disease_profile.iterrows():
        disease_name = str(profile_row["Disease"]).strip()
        tests_field = str(profile_row["Tests"]).strip()
        if not tests_field or tests_field.lower() == "nan":
            empty_test_lists.append(disease_name)
            continue
        for raw_test_name in tests_field.split(";"):
            test_name = raw_test_name.strip()
            if not test_name:
                empty_test_lists.append(disease_name)
                continue
            if test_name not in catalogue_test_names:
                unknown_tests.add(test_name)

    if empty_test_lists:
        errors.append(
            "Empty Tests field for diseases: " + ", ".join(sorted(set(empty_test_lists)))
        )
    if unknown_tests:
        errors.append(
            "Tests in disease_profile not found in tests.csv:\n    - "
            + "\n    - ".join(sorted(unknown_tests))
        )

    # BaseSeverity / Gender / Chronic allowed values
    allowed_severity = set(SEVERITY_BASE_POINTS.keys())
    bad_severity = sorted(
        set(disease_profile["BaseSeverity"].astype(str).str.strip()) - allowed_severity
    )
    if bad_severity:
        errors.append(f"Invalid BaseSeverity values: {bad_severity}")

    allowed_gender = {"Any", "Female-mostly", "Male-mostly"}
    bad_gender = sorted(
        set(disease_profile["Gender"].astype(str).str.strip()) - allowed_gender
    )
    if bad_gender:
        errors.append(f"Invalid Gender values: {bad_gender}")

    allowed_chronic = {"Yes", "No"}
    bad_chronic = sorted(
        set(disease_profile["Chronic"].astype(str).str.strip()) - allowed_chronic
    )
    if bad_chronic:
        errors.append(f"Invalid Chronic values: {bad_chronic}")

    if errors:
        raise ValueError(
            "Mapping validation failed:\n  - " + "\n  - ".join(errors)
        )

    print(f"Diseases checked:     {len(clean_diseases)}")
    print(f"Profile rows:         {len(disease_profile)}")
    print(f"Tests in catalogue:   {len(catalogue_test_names)}")
    print("Validation OK.")
    return disease_profile, tests_catalogue


# ===========================================================================
# Step 3–7 — build training data
# ===========================================================================

def _one_hot_symptom_vector(
    clean_row: pd.Series,
    symptom_list: list[str],
    text_symptom_columns: list[str],
) -> dict[str, int]:
    """Convert Symptom_1..N text cells into a 0/1 dict keyed by symptoms.txt order."""
    present_symptoms: set[str] = set()
    for column_name in text_symptom_columns:
        raw_value = clean_row[column_name]
        if pd.isna(raw_value):
            continue
        text = str(raw_value).strip()
        if not text or text.lower() == "nan":
            continue
        present_symptoms.add(normalize_symptom_name(text))

    return {
        symptom_name: (1 if symptom_name in present_symptoms else 0)
        for symptom_name in symptom_list
    }


def _keep_symptom_subset(
    symptom_flags: dict[str, int],
    rng: np.random.Generator,
    *,
    keep_all: bool,
) -> dict[str, int]:
    """
    Copy 1 keeps all present symptoms.
    Other copies keep a random KEEP_SYMPTOM_MIN..KEEP_SYMPTOM_MAX fraction
    (at least MIN_SYMPTOMS, or all if the row has fewer).
    """
    updated_flags = {name: 0 for name in symptom_flags}
    present_names = [name for name, flag in symptom_flags.items() if flag == 1]
    if not present_names:
        return updated_flags

    if keep_all or len(present_names) <= MIN_SYMPTOMS:
        for name in present_names:
            updated_flags[name] = 1
        return updated_flags

    keep_fraction = float(rng.uniform(KEEP_SYMPTOM_MIN, KEEP_SYMPTOM_MAX))
    keep_count = int(round(keep_fraction * len(present_names)))
    keep_count = max(MIN_SYMPTOMS, min(len(present_names), keep_count))

    chosen = rng.choice(present_names, size=keep_count, replace=False)
    for name in chosen:
        updated_flags[str(name)] = 1
    return updated_flags


def _sample_gender(gender_rule: str, rng: np.random.Generator) -> int:
    """Return 1 = Male, 0 = Female according to Gender rule in disease_profile."""
    rule = gender_rule.strip()
    if rule == "Any":
        return int(rng.random() < 0.5)
    if rule == "Male-mostly":
        return int(rng.random() < GENDER_MOSTLY_PROB)
    if rule == "Female-mostly":
        # mostly female => Male with (1 - GENDER_MOSTLY_PROB)
        return int(rng.random() < (1.0 - GENDER_MOSTLY_PROB))
    raise ValueError(f"Unknown Gender rule: {gender_rule}")


def _sample_duration_days(is_chronic: bool, rng: np.random.Generator) -> int:
    if is_chronic:
        low, high = DURATION_CHRONIC_RANGE
    else:
        low, high = DURATION_ACUTE_RANGE
    return int(rng.integers(low, high + 1))


def _sample_intensity(base_severity: str, rng: np.random.Generator) -> int:
    low, high = INTENSITY_RANGE_BY_SEVERITY[base_severity]
    return int(rng.integers(low, high + 1))


def _compute_severity_label(
    base_severity: str,
    intensity: int,
    duration_days: int,
    is_chronic: bool,
    age: int,
    has_diabetes: int,
    has_hypertension: int,
    has_asthma: int,
    symptom_weight_sum: int,
) -> str:
    """Points system from config -> Mild / Moderate / Severe."""
    points = SEVERITY_BASE_POINTS[base_severity]

    if intensity >= SEVERITY_INTENSITY_HIGH:
        points += SEVERITY_POINTS_INTENSITY_HIGH
    elif SEVERITY_INTENSITY_MID_MIN <= intensity <= SEVERITY_INTENSITY_MID_MAX:
        points += SEVERITY_POINTS_INTENSITY_MID

    if (not is_chronic) and duration_days > SEVERITY_DURATION_THRESHOLD_DAYS:
        points += SEVERITY_POINTS_LONG_DURATION

    if age >= SEVERITY_AGE_OLD_MIN or age <= SEVERITY_AGE_YOUNG_MAX:
        points += SEVERITY_POINTS_AGE

    condition_count = has_diabetes + has_hypertension + has_asthma
    points += min(
        condition_count * SEVERITY_POINTS_PER_CONDITION,
        SEVERITY_CONDITION_POINTS_MAX,
    )

    if symptom_weight_sum >= SEVERITY_SYMPTOM_WEIGHT_THRESHOLD:
        points += SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT

    if points <= SEVERITY_LABEL_MILD_MAX:
        return "Mild"
    if points <= SEVERITY_LABEL_MODERATE_MAX:
        return "Moderate"
    return "Severe"


def _symptom_weight_sum(
    symptom_flags: dict[str, int],
    weight_map: dict[str, int],
) -> int:
    total = 0
    for symptom_name, flag in symptom_flags.items():
        if flag == 1:
            total += int(weight_map.get(symptom_name, 0))
    return total


def build_training_data() -> pd.DataFrame:
    """
    Build training_data.csv from clean_dataset + disease_profile + severity weights.

    Keeps base_id for later group-aware splits. Drops Disease from the saved file.
    """
    print("=" * 60)
    print("BUILD TRAINING DATA")
    print("=" * 60)

    clean_dataset = pd.read_csv(CLEAN_DATASET_CSV)
    disease_profile, tests_catalogue = validate_mapping()
    symptom_list = load_symptom_list()
    weight_map = load_severity_weight_map()
    text_symptom_columns = symptom_column_names(clean_dataset)

    # Profile lookup by exact Disease name
    profile_by_disease = {
        str(row["Disease"]).strip(): row
        for _, row in disease_profile.iterrows()
    }

    # Ordered test columns from catalogue
    catalogue_test_names = [
        str(name).strip() for name in tests_catalogue["TestName"].tolist()
    ]
    test_columns = [test_column_name(name) for name in catalogue_test_names]
    test_name_to_column = {
        name: test_column_name(name) for name in catalogue_test_names
    }

    rng = np.random.default_rng(RANDOM_STATE)
    training_rows: list[dict] = []

    for _, clean_row in clean_dataset.iterrows():
        disease_name = str(clean_row["Disease"]).strip()
        base_id = int(clean_row["base_id"])
        profile_row = profile_by_disease[disease_name]

        base_severity = str(profile_row["BaseSeverity"]).strip()
        gender_rule = str(profile_row["Gender"]).strip()
        age_min = int(profile_row["AgeMin"])
        age_max = int(profile_row["AgeMax"])
        is_chronic = str(profile_row["Chronic"]).strip() == "Yes"

        disease_tests = [
            token.strip()
            for token in str(profile_row["Tests"]).split(";")
            if token.strip()
        ]

        base_symptom_flags = _one_hot_symptom_vector(
            clean_row, symptom_list, text_symptom_columns
        )

        for copy_index in range(AUGMENT_COPIES):
            # copy 0 keeps ALL symptoms; others keep a random 40-80% subset
            symptom_flags = _keep_symptom_subset(
                base_symptom_flags,
                rng,
                keep_all=(copy_index == 0),
            )

            age = int(rng.integers(age_min, age_max + 1))
            gender = _sample_gender(gender_rule, rng)
            duration_days = _sample_duration_days(is_chronic, rng)
            intensity = _sample_intensity(base_severity, rng)
            frequency = int(rng.integers(0, 3))  # 0 / 1 / 2

            has_diabetes = int(rng.random() < CONDITION_PROB)
            has_hypertension = int(rng.random() < CONDITION_PROB)
            has_asthma = int(rng.random() < CONDITION_PROB)

            # Severity AFTER symptoms are reduced
            weight_sum = _symptom_weight_sum(symptom_flags, weight_map)
            severity_label = _compute_severity_label(
                base_severity=base_severity,
                intensity=intensity,
                duration_days=duration_days,
                is_chronic=is_chronic,
                age=age,
                has_diabetes=has_diabetes,
                has_hypertension=has_hypertension,
                has_asthma=has_asthma,
                symptom_weight_sum=weight_sum,
            )

            row_record: dict = {
                "base_id": base_id,
                **symptom_flags,
                "age": age,
                "gender": gender,
                "duration_days": duration_days,
                "intensity": intensity,
                "frequency": frequency,
                "has_diabetes": has_diabetes,
                "has_hypertension": has_hypertension,
                "has_asthma": has_asthma,
            }

            # Multi-label test targets
            for column_name in test_columns:
                row_record[column_name] = 0
            for test_name in disease_tests:
                row_record[test_name_to_column[test_name]] = 1

            row_record["severity"] = severity_label
            training_rows.append(row_record)

    training_data = pd.DataFrame(training_rows)

    # Feature list = model inputs only (no targets, no base_id)
    demographic_feature_names = [
        "age",
        "gender",
        "duration_days",
        "intensity",
        "frequency",
        "has_diabetes",
        "has_hypertension",
        "has_asthma",
    ]
    feature_names = symptom_list + demographic_feature_names

    # Persist
    PROCESSED_DIR.mkdir(parents=True, exist_ok=True)
    training_data.to_csv(TRAINING_DATA_CSV, index=False)
    FEATURE_LIST_PATH.write_text(
        json.dumps(feature_names, indent=2), encoding="utf-8"
    )
    TEST_LIST_PATH.write_text(
        json.dumps(test_columns, indent=2), encoding="utf-8"
    )

    # --- Print summary ---
    total_rows = len(training_data)
    severity_counts = training_data["severity"].value_counts()
    severity_percent = training_data["severity"].value_counts(normalize=True) * 100

    print(f"\nTotal training rows:  {total_rows}")
    print(f"Number of features:   {len(feature_names)}")
    print(f"Number of test cols:  {len(test_columns)}")
    print(f"base_id kept:         yes (for grouped splits)")
    print(f"Disease dropped:      yes")

    print("\n--- Severity class balance ---")
    for label_name in ["Mild", "Moderate", "Severe"]:
        count = int(severity_counts.get(label_name, 0))
        percent = float(severity_percent.get(label_name, 0.0))
        print(f"  {label_name:<10} {count:>6}  ({percent:5.1f}%)")

    print("\n--- Positives per test column ---")
    low_positive_tests: list[tuple[str, int]] = []
    for column_name in test_columns:
        positive_count = int(training_data[column_name].sum())
        print(f"  {column_name}: {positive_count}")
        if positive_count < TEST_POSITIVE_WARN_MIN:
            low_positive_tests.append((column_name, positive_count))

    if low_positive_tests:
        print(
            f"\nWARNING: {len(low_positive_tests)} test column(s) have "
            f"< {TEST_POSITIVE_WARN_MIN} positives:"
        )
        for column_name, positive_count in low_positive_tests:
            print(f"  - {column_name}: {positive_count}")
    else:
        print(f"\nAll test columns have >= {TEST_POSITIVE_WARN_MIN} positives.")

    print("\n--- Saved ---")
    print(f"Training data -> {TRAINING_DATA_CSV}")
    print(f"Feature list  -> {FEATURE_LIST_PATH}")
    print(f"Test list     -> {TEST_LIST_PATH}")
    print("\nDone.")

    return training_data


if __name__ == "__main__":
    clean_raw_data()
    validate_mapping()
    build_training_data()
