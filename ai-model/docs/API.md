# Health Test Recommendation API

Base URL: `http://localhost:8000`

Swagger UI: `http://localhost:8000/docs`

All JSON field names are **snake_case**. This is the contract for the .NET `MlRecommendationService`.

## Run

From the `ai-model/` folder (with the project venv active):

```bash
uvicorn api.main:app --port 8000 --reload
```

On startup the service loads `models/best_model.joblib`, builds SHAP explainers once, runs one warm-up prediction, and logs:

`Model v3 loaded: severity=RandomForest, tests=RandomForest`

---

## GET /health

Liveness + which models are loaded.

**Response `200`**

```json
{
  "status": "ok",
  "version": "v3",
  "severity_model": "RandomForest",
  "tests_model": "RandomForest"
}
```

---

## GET /symptoms

Symptom feature names the model accepts (from the saved `feature_list`, context columns excluded). Sorted by `display_name`.

**Response `200`** (131 items; sample)

```json
[
  {
    "name": "abdominal_pain",
    "display_name": "Abdominal pain"
  },
  {
    "name": "abnormal_menstruation",
    "display_name": "Abnormal menstruation"
  },
  {
    "name": "acidity",
    "display_name": "Acidity"
  }
]
```

Use `name` values in `POST /predict` → `symptoms`.

---

## GET /tests

Catalogue from `data/mapping/tests.csv`.

**Response `200`** (46 items; sample)

```json
[
  {
    "name": "CBC",
    "description": "Complete Blood Count - checks red and white blood cells and platelets for infection or anemia"
  },
  {
    "name": "ESR",
    "description": "Erythrocyte Sedimentation Rate - shows inflammation in the body"
  },
  {
    "name": "CRP",
    "description": "C-Reactive Protein - measures inflammation or infection"
  }
]
```

---

## POST /predict

### Request body

| Field | Type | Rules |
|-------|------|--------|
| `symptoms` | `string[]` | At least 1 item. Use names from `GET /symptoms`. |
| `age` | `int` | 1–120 |
| `gender` | `string` | `"male"` or `"female"` (case-insensitive) |
| `duration_days` | `int` | 0–365 |
| `intensity` | `int` | 1–10 |
| `frequency` | `int` | 0, 1, or 2. Default `1` |
| `conditions` | `string[]` | Subset of `"diabetes"`, `"hypertension"`, `"asthma"`. Default `[]` |

The API maps `conditions` to model flags `has_diabetes` / `has_hypertension` / `has_asthma` before calling the model.

### Example request (dengue-like)

```json
{
  "symptoms": [
    "high_fever",
    "headache",
    "joint_pain",
    "pain_behind_the_eyes",
    "skin_rash"
  ],
  "age": 25,
  "gender": "male",
  "duration_days": 4,
  "intensity": 8,
  "frequency": 1,
  "conditions": []
}
```

### Example response `200` (real output from model v3)

```json
{
  "severity": "Severe",
  "severity_confidence": 0.4417,
  "severity_reasons": [
    "intensity 8/10",
    "high fever",
    "joint pain"
  ],
  "severity_explanation": "Severe because of intensity 8/10, high fever and joint pain.",
  "severity_probabilities": {
    "Mild": 0.1243,
    "Moderate": 0.434,
    "Severe": 0.4417
  },
  "recommended_tests": [
    {
      "test": "CBC",
      "column": "test_CBC",
      "confidence": 0.9162,
      "probability": 0.9162,
      "predicted": true,
      "priority": "Recommended",
      "reasons": [
        "high fever",
        "symptoms for 4 days",
        "pain behind the eyes"
      ],
      "explanation": "Recommended because of high fever, symptoms for 4 days and pain behind the eyes."
    },
    {
      "test": "Dengue NS1 Antigen",
      "column": "test_Dengue_NS1_Antigen",
      "confidence": 0.577,
      "probability": 0.577,
      "predicted": true,
      "priority": "Likely needed",
      "reasons": [
        "pain behind the eyes",
        "joint pain",
        "symptoms for 4 days"
      ],
      "explanation": "Recommended because of pain behind the eyes, joint pain and symptoms for 4 days."
    },
    {
      "test": "Dengue IgM/IgG",
      "column": "test_Dengue_IgM/IgG",
      "confidence": 0.577,
      "probability": 0.577,
      "predicted": true,
      "priority": "Likely needed",
      "reasons": [
        "pain behind the eyes",
        "joint pain",
        "symptoms for 4 days"
      ],
      "explanation": "Recommended because of pain behind the eyes, joint pain and symptoms for 4 days."
    }
  ],
  "consider_tests": [],
  "top_tests": [
    {
      "test": "CBC",
      "column": "test_CBC",
      "probability": 0.9162
    },
    {
      "test": "Dengue NS1 Antigen",
      "column": "test_Dengue_NS1_Antigen",
      "probability": 0.577
    },
    {
      "test": "Dengue IgM/IgG",
      "column": "test_Dengue_IgM/IgG",
      "probability": 0.577
    },
    {
      "test": "Malaria Parasite (MP) Test",
      "column": "test_Malaria_Parasite_(MP)_Test",
      "probability": 0.0856
    },
    {
      "test": "LFT",
      "column": "test_LFT",
      "probability": 0.0788
    }
  ],
  "warnings": [],
  "test_threshold": 0.4,
  "threshold": 0.4,
  "tests_threshold": 0.4,
  "t_severe": 0.4,
  "severity_model": "RandomForest",
  "tests_model": "RandomForest",
  "version": "v3"
}
```

### Fields the .NET app should use

- `severity`, `severity_confidence`, `severity_explanation`
- `recommended_tests[]`: `test`, `probability`, `priority`, `explanation` (and optional `reasons`)
- `consider_tests[]`: `name`, `probability`, `priority`, `explanation`
- `warnings[]`
- `severity_model`, `tests_model`, `version`

Priority bands (unchanged from Step 7):

- **Recommended** — probability ≥ 0.8
- **Likely needed** — probability ≥ tests threshold (0.4)
- **Consider** — in `consider_tests` when 0.2 ≤ probability &lt; 0.4

---

## Errors

### Validation `422`

Invalid body (e.g. `intensity: 15`):

```json
{
  "detail": "intensity: Input should be less than or equal to 10",
  "errors": [
    {
      "type": "less_than_equal",
      "loc": ["body", "intensity"],
      "msg": "Input should be less than or equal to 10",
      "input": 15,
      "ctx": { "le": 10 }
    }
  ]
}
```

### Unexpected `500`

```json
{
  "error": "…"
}
```

The server also logs the exception stack trace.
