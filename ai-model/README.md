# AI Model — Health Test Recommendation

Clean folder layout for the ML service (FastAPI later).

## Structure

```
ai-model/
├── data/
│   ├── raw/          # original Kaggle CSVs (never edit)
│   ├── mapping/      # disease_tests.csv, tests.csv (later)
│   └── processed/    # training_data.csv, feature lists (later)
├── notebooks/        # step-by-step experiments
├── src/              # Python pipeline code
├── api/              # FastAPI app (later)
├── models/           # saved .joblib models + metrics
├── reports/          # charts for thesis
├── tests/            # pytest
├── requirements.txt
└── README.md
```

## Setup

```powershell
cd ai-model
python -m venv venv
.\venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
```
