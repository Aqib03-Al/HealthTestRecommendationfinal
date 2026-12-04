"""
Data preparation pipeline.

1) clean_raw_data()      - merge itachi + curated -> clean_dataset_v2.csv
2) validate_mapping()    - check disease_profile.csv + tests.csv + symptom weights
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
    CURATED_DATASET_CSV,
    CURATED_SYMPTOM_SEVERITY_CSV,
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
    MAPPING_DIR,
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

DURATION_OVERRIDES_CSV = MAPPING_DIR / "duration_overrides.csv"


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
    """Symptoms present in the dataset but absent from the severity weight table."""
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


def _normalise_disease_symptom_frame(dataset: pd.DataFrame) -> pd.DataFrame:
    """Strip disease names and normalise every Symptom_* cell."""
    cleaned = dataset.copy()
    cleaned["Disease"] = cleaned["Disease"].astype(str).str.strip()
    for column_name in symptom_column_names(cleaned):
        cleaned[column_name] = cleaned[column_name].apply(
            lambda cell: normalize_symptom_name(cell)
            if pd.notna(cell) and str(cell).strip() != ""
            else cell
        )
    return cleaned


def _load_severity_table(csv_path: Path) -> pd.DataFrame:
    """Load a Symptom,weight CSV and normalise symptom names."""
    table = pd.read_csv(csv_path)
    if "Symptom" not in table.columns or "weight" not in table.columns:
        raise ValueError(
            f"{csv_path.name} must have columns Symptom, weight"
        )
    table = table.copy()
    table["Symptom"] = table["Symptom"].map(normalize_symptom_name)
    table["weight"] = table["weight"].astype(int)
    return table


# Itachi Symptom-severity.csv typos that must map onto dataset symptom names.
_SEVERITY_NAME_ALIASES = {
    "foul_smell_ofurine": "foul_smell_of_urine",
}


def load_severity_weight_map() -> dict[str, int]:
    """
    Map normalised symptom name -> weight.

    Merges itachi Symptom-severity.csv with curated_symptom_severity.csv
    (curated fills / overrides missing names). Applies known itachi name aliases.
    """
    itachi_table = _load_severity_table(SYMPTOM_SEVERITY_CSV)
    weight_map: dict[str, int] = {}
    for _, row in itachi_table.iterrows():
        name = str(row["Symptom"])
        weight_map[name] = int(row["weight"])
        alias = _SEVERITY_NAME_ALIASES.get(name)
        if alias:
            weight_map[alias] = int(row["weight"])

    if CURATED_SYMPTOM_SEVERITY_CSV.is_file():
        curated_table = _load_severity_table(CURATED_SYMPTOM_SEVERITY_CSV)
        for _, row in curated_table.iterrows():
            weight_map[str(row["Symptom"])] = int(row["weight"])

    return weight_map


def merged_severity_table() -> pd.DataFrame:
    """DataFrame view of the merged symptom weight map (for missing-weight checks)."""
    weight_map = load_severity_weight_map()
    return pd.DataFrame(
        {
            "Symptom": list(weight_map.keys()),
            "weight": list(weight_map.values()),
        }
    )


# ===========================================================================
# Step 1 — clean raw data (itachi + curated)
# ===========================================================================

def clean_raw_data() -> pd.DataFrame:
    """
    Load itachi + curated symptom tables, normalise, dedupe, write clean_dataset_v2.

    Returns the cleaned unique-row DataFrame (with base_id and source).
    """
    print("=" * 60)
    print("CLEANING STEP - itachi + curated")
    print("=" * 60)

    if not DATASET_CSV.is_file():
        raise FileNotFoundError(f"Missing itachi dataset: {DATASET_CSV}")
    if not CURATED_DATASET_CSV.is_file():
        raise FileNotFoundError(f"Missing curated dataset: {CURATED_DATASET_CSV}")

    itachi_raw = pd.read_csv(DATASET_CSV)
    curated_raw = pd.read_csv(CURATED_DATASET_CSV)

    print(f"\nLoaded itachi:  {DATASET_CSV}  ({len(itachi_raw)} rows)")
    print(f"Loaded curated: {CURATED_DATASET_CSV}  ({len(curated_raw)} rows)")

    itachi_clean = _normalise_disease_symptom_frame(itachi_raw)
    itachi_clean["source"] = "itachi"

    curated_clean = _normalise_disease_symptom_frame(curated_raw)
    curated_clean["source"] = "curated"

    # Align symptom columns so concat keeps Symptom_1..N in order
    all_symptom_cols = sorted(
        set(symptom_column_names(itachi_clean))
        | set(symptom_column_names(curated_clean)),
        key=lambda name: int(str(name).split("_", 1)[1]),
    )
    for frame in (itachi_clean, curated_clean):
        for column_name in all_symptom_cols:
            if column_name not in frame.columns:
                frame[column_name] = pd.NA

    ordered_columns = ["Disease"] + all_symptom_cols + ["source"]
    combined = pd.concat(
        [itachi_clean[ordered_columns], curated_clean[ordered_columns]],
        ignore_index=True,
    )

    rows_before = len(combined)
    # Exact Disease + symptom pattern; keep first (itachi preferred over curated)
    dedupe_subset = ["Disease"] + all_symptom_cols
    cleaned_unique = (
        combined.drop_duplicates(subset=dedupe_subset, keep="first")
        .reset_index(drop=True)
    )
    cleaned_unique.insert(0, "base_id", range(len(cleaned_unique)))

    rows_after = len(cleaned_unique)
    unique_diseases = sorted(cleaned_unique["Disease"].unique().tolist())
    unique_symptoms = collect_unique_symptoms(cleaned_unique)
    rows_per_disease = cleaned_unique["Disease"].value_counts()
    source_counts = cleaned_unique["source"].value_counts()
    severity_table = merged_severity_table()
    missing_severity_weights = find_symptoms_missing_severity(
        unique_symptoms, severity_table
    )

    PROCESSED_DIR.mkdir(parents=True, exist_ok=True)
    cleaned_unique.to_csv(CLEAN_DATASET_CSV, index=False)
    save_text_list(unique_diseases, DISEASES_LIST_PATH)
    save_text_list(unique_symptoms, SYMPTOMS_LIST_PATH)

    print("\n--- Summary ---")
    print(f"Rows before (concat):     {rows_before}")
    print(f"Rows after (unique):      {rows_after}")
    print(f"Duplicates removed:       {rows_before - rows_after}")
    print(f"Rows per source:")
    for source_name in ("itachi", "curated"):
        print(f"  {source_name:<10} {int(source_counts.get(source_name, 0))}")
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
    Ensure disease_profile.csv, tests.csv, and symptom weights cover clean_dataset_v2.

    - Every Disease in clean_dataset_v2 exists in disease_profile (exact match after strip)
    - Every test listed in disease_profile exists in tests.csv
    - Every symptom in the clean dataset has a severity weight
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
    # Deduplicate profile rows (mapping file may list new diseases twice)
    disease_profile = disease_profile.drop_duplicates(
        subset=["Disease"], keep="last"
    ).reset_index(drop=True)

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

    # Exact disease coverage (strip both sides)
    clean_diseases = set(clean_dataset["Disease"].astype(str).str.strip().unique())
    profile_diseases = set(disease_profile["Disease"].astype(str).str.strip().unique())
    missing_in_profile = sorted(clean_diseases - profile_diseases)
    if missing_in_profile:
        errors.append(
            "Diseases in clean_dataset_v2 missing from disease_profile.csv:\n    - "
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

    # Every symptom must have a weight (itachi + curated merged)
    unique_symptoms = collect_unique_symptoms(clean_dataset)
    weight_map = load_severity_weight_map()
    missing_weights = sorted(set(unique_symptoms) - set(weight_map.keys()))
    if missing_weights:
        errors.append(
            "Symptoms in clean_dataset_v2 missing a severity weight "
            "(itachi + curated):\n    - "
            + "\n    - ".join(missing_weights)
        )

    # BaseSeverity / Gender / Chronic allowed values
    allowed_severity = set(SEVERITY_BASE_POINTS.keys())
    bad_severity = sorted(
        set(disease_profile["BaseSeverity"].astype(str).str.strip()) - allowed_severity
    )
    if bad_severity:
        errors.append(f"Invalid BaseSeverity values: {bad_severity}")

    # Male/Female = strict (always that sex). *-mostly = probabilistic.
    allowed_gender = {"Any", "Female-mostly", "Male-mostly", "Male", "Female"}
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
    print(f"Symptoms with weight: {len(unique_symptoms)}")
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
    if rule == "Male":
        return 1
    if rule == "Female":
        return 0
    if rule == "Male-mostly":
        return int(rng.random() < GENDER_MOSTLY_PROB)
    if rule == "Female-mostly":
        # mostly female => Male with (1 - GENDER_MOSTLY_PROB)
        return int(rng.random() < (1.0 - GENDER_MOSTLY_PROB))
    raise ValueError(f"Unknown Gender rule: {gender_rule}")


def load_duration_overrides(
    profile_diseases: set[str],
) -> dict[str, tuple[int, int]]:
    """
    Load Disease -> (DurationMin, DurationMax) from duration_overrides.csv.

    Every Disease in the file must exist in disease_profile (exact strip match).
    """
    if not DURATION_OVERRIDES_CSV.is_file():
        print(f"Note: no {DURATION_OVERRIDES_CSV.name} — using acute/chronic ranges only.")
        return {}

    table = pd.read_csv(DURATION_OVERRIDES_CSV)
    required = {"Disease", "DurationMin", "DurationMax"}
    if not required.issubset(table.columns):
        raise ValueError(
            f"{DURATION_OVERRIDES_CSV.name} needs columns {sorted(required)}; "
            f"found {list(table.columns)}"
        )

    overrides: dict[str, tuple[int, int]] = {}
    missing: list[str] = []
    for _, row in table.iterrows():
        disease_name = str(row["Disease"]).strip()
        if disease_name not in profile_diseases:
            missing.append(disease_name)
            continue
        low = int(row["DurationMin"])
        high = int(row["DurationMax"])
        if low > high:
            raise ValueError(
                f"{DURATION_OVERRIDES_CSV.name}: DurationMin > DurationMax "
                f"for '{disease_name}' ({low} > {high})"
            )
        overrides[disease_name] = (low, high)

    if missing:
        raise ValueError(
            "duration_overrides.csv diseases missing from disease_profile.csv:\n  - "
            + "\n  - ".join(sorted(missing))
        )

    print(
        f"Duration overrides loaded: {len(overrides)} diseases "
        f"from {DURATION_OVERRIDES_CSV.name}"
    )
    return overrides


def _sample_duration_days(
    is_chronic: bool,
    rng: np.random.Generator,
    *,
    override_range: tuple[int, int] | None = None,
) -> int:
    if override_range is not None:
        low, high = override_range
    elif is_chronic:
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
    duration_overrides = load_duration_overrides(set(profile_by_disease.keys()))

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
        duration_override = duration_overrides.get(disease_name)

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
            duration_days = _sample_duration_days(
                is_chronic, rng, override_range=duration_override
            )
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
    n_diseases = int(clean_dataset["Disease"].nunique())
    n_symptoms = len(symptom_list)
    n_tests = len(test_columns)

    print(f"\nTotal training rows:  {total_rows}")
    print(f"Number of features:   {len(feature_names)}")
    print(f"Number of diseases:   {n_diseases}")
    print(f"Number of symptoms:   {n_symptoms}")
    print(f"Number of tests:      {n_tests}")
    print(f"base_id kept:         yes (for grouped splits)")
    print(f"Disease dropped:      yes")

    if "source" in clean_dataset.columns:
        source_counts = clean_dataset["source"].value_counts()
        print("\n--- Clean rows per source ---")
        for source_name in ("itachi", "curated"):
            clean_count = int(source_counts.get(source_name, 0))
            print(
                f"  {source_name:<10} clean={clean_count:>4}  "
                f"augmented~={clean_count * AUGMENT_COPIES}"
            )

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
