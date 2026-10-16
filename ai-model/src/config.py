"""Central paths and settings. All other modules import from here."""
from pathlib import Path

# ai-model/ project root (parent of src/)
PROJECT_ROOT = Path(__file__).resolve().parent.parent

DATA_DIR = PROJECT_ROOT / "data"
RAW_DIR = DATA_DIR / "raw"
PROCESSED_DIR = DATA_DIR / "processed"
MAPPING_DIR = DATA_DIR / "mapping"

MODELS_DIR = PROJECT_ROOT / "models"
REPORTS_DIR = PROJECT_ROOT / "reports"
NOTEBOOKS_DIR = PROJECT_ROOT / "notebooks"
API_DIR = PROJECT_ROOT / "api"

RANDOM_STATE = 42
