"""Central paths and settings. All other modules import from here."""
from pathlib import Path

# ai-model/ project root (parent of src/)
PROJECT_ROOT = Path(__file__).resolve().parent.parent

DATA_DIR = PROJECT_ROOT / "data"

# Folder on disk is "itchi" (Kaggle itachi9604 dataset)
RAW_DIR = DATA_DIR / "raw" / "itchi"
# Folder on disk is "Curated" (Windows paths are case-insensitive)
CURATED_DIR = DATA_DIR / "curated"
PROCESSED_DIR = DATA_DIR / "processed"
MAPPING_DIR = DATA_DIR / "mapping"

MODELS_DIR = PROJECT_ROOT / "models"
REPORTS_DIR = PROJECT_ROOT / "reports"
NOTEBOOKS_DIR = PROJECT_ROOT / "notebooks"
API_DIR = PROJECT_ROOT / "api"

# ---------------------------------------------------------------------------
# File paths
# ---------------------------------------------------------------------------
DATASET_CSV = RAW_DIR / "dataset.csv"
SYMPTOM_SEVERITY_CSV = RAW_DIR / "Symptom-severity.csv"

CURATED_DATASET_CSV = CURATED_DIR / "curated_dataset.csv"
CURATED_SYMPTOM_SEVERITY_CSV = CURATED_DIR / "curated_symptom_severity.csv"

# v4 combined clean file (itachi + curated). Legacy v3 file kept as clean_dataset.csv.
CLEAN_DATASET_CSV = PROCESSED_DIR / "clean_dataset_v2.csv"
CLEAN_DATASET_V1_CSV = PROCESSED_DIR / "clean_dataset.csv"
CLEAN_DATASET_V2_CSV = CLEAN_DATASET_CSV
DISEASES_LIST_PATH = PROCESSED_DIR / "diseases.txt"
SYMPTOMS_LIST_PATH = PROCESSED_DIR / "symptoms.txt"

DISEASE_PROFILE_CSV = MAPPING_DIR / "disease_profile.csv"
TESTS_CSV = MAPPING_DIR / "tests.csv"
ACCEPTANCE_CASES_CSV = MAPPING_DIR / "acceptance_cases.csv"

TRAINING_DATA_CSV = PROCESSED_DIR / "training_data.csv"
FEATURE_LIST_PATH = PROCESSED_DIR / "feature_list.json"
TEST_LIST_PATH = PROCESSED_DIR / "test_list.json"

BEST_MODEL_PATH = MODELS_DIR / "best_model.joblib"
BEST_MODEL_V3_PATH = MODELS_DIR / "best_model_v3.joblib"
METRICS_PATH = MODELS_DIR / "metrics.json"
METRICS_V3_PATH = MODELS_DIR / "metrics_v3.json"

RANDOM_STATE = 42

# Minimum predicted probability to include a test in recommendations
TEST_CONFIDENCE_MIN = 0.5

# ---------------------------------------------------------------------------
# Augmentation / synthetic feature generation
# ---------------------------------------------------------------------------
AUGMENT_COPIES = 8
# Keep a random fraction of present symptoms on copies 2..N (copy 1 keeps all)
KEEP_SYMPTOM_MIN = 0.4
KEEP_SYMPTOM_MAX = 0.8
MIN_SYMPTOMS = 3
# Legacy (unused after sparse-augmentation fix; kept for reference)
DROP_SYMPTOM_PROB = 0.3
GENDER_MOSTLY_PROB = 0.75
CONDITION_PROB = 0.15

# Threshold candidates tuned on a train-only validation split
TEST_THRESHOLD_CANDIDATES = (0.2, 0.3, 0.4, 0.5)

# Duration ranges: (min_days, max_days)
DURATION_ACUTE_RANGE = (1, 10)       # Chronic == No
DURATION_CHRONIC_RANGE = (14, 180)   # Chronic == Yes

# Intensity ranges by BaseSeverity: (min, max) inclusive
INTENSITY_RANGE_BY_SEVERITY = {
    "Mild": (1, 6),
    "Moderate": (3, 8),
    "Severe": (6, 10),
}

# ---------------------------------------------------------------------------
# Severity label points system (tunable)
# ---------------------------------------------------------------------------
SEVERITY_BASE_POINTS = {
    "Mild": 0,
    "Moderate": 3,
    "Severe": 6,
}

# Intensity bonuses
SEVERITY_INTENSITY_HIGH = 8          # intensity >= 8  -> +2
SEVERITY_INTENSITY_MID_MIN = 5       # intensity 5..7  -> +1
SEVERITY_INTENSITY_MID_MAX = 7
SEVERITY_POINTS_INTENSITY_HIGH = 2
SEVERITY_POINTS_INTENSITY_MID = 1

# Duration bonus (only for non-chronic diseases)
SEVERITY_DURATION_THRESHOLD_DAYS = 14
SEVERITY_POINTS_LONG_DURATION = 1

# Age bonus
SEVERITY_AGE_YOUNG_MAX = 5           # age <= 5
SEVERITY_AGE_OLD_MIN = 65            # age >= 65
SEVERITY_POINTS_AGE = 1

# Existing conditions (diabetes / hypertension / asthma), capped
SEVERITY_POINTS_PER_CONDITION = 1
SEVERITY_CONDITION_POINTS_MAX = 2

# Symptom-weight sum bonus
SEVERITY_SYMPTOM_WEIGHT_THRESHOLD = 30
SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT = 1

# Final label thresholds on total points
SEVERITY_LABEL_MILD_MAX = 2          # points <= 2 -> Mild
SEVERITY_LABEL_MODERATE_MAX = 5      # points 3..5 -> Moderate; else Severe

# Warn if a test column has fewer positives than this
TEST_POSITIVE_WARN_MIN = 20
