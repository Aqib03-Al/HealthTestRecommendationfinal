Last updated: October 17, 2026

## Step 1 — Project structure ✅
- Clean ai-model structure; branch ml-model; venv; raw itachi9604 data in data/raw/itchi

## Step 2 — Dataset cleaning ✅  (src/prepare_data.py: clean_raw_data)
- 4920 rows -> 304 unique rows (4616 duplicates); 41 diseases; 131 symptoms
- Outputs: data/processed/clean_dataset.csv, diseases.txt, symptoms.txt

## Step 3 — Disease mapping ✅  (data/mapping/)
- disease_profile.csv + tests.csv (41 diseases, 46 tests)

## Step 4 — Training data ✅ → Step 6b sparse augmentation
- AUGMENT_COPIES=8; copy 1 = all symptoms; copies 2–8 keep random 40–80% (min 3)
- Rows: **2432** (304 × 8). Mild 37.8% / Moderate 40.6% / Severe 21.5%

## Step 5 / 6 — Train + Predict ✅
- See Step 6c for current v2 selection + metrics

## Step 6b — Sparse-symptom augmentation ✅
- Fixed dengue-5 / malaria sparse cases (see check_before → earlier check_after)
- Bug found: class_weight="balanced" on TESTS models collapsed RF/DT test F1;
  combined-score selection then picked NaiveBayes (severity acc ~0.52)

## Step 6c — Per-task model selection fix ✅  (Oct 17, 2026)  version **v2**
**Fixes:**
- `class_weight="balanced"` only on DT/RF **severity** models; tests models unweighted
- Best **severity** model = highest severity macro F1 (TEST)
- Best **tests** model = highest tests micro F1 (TEST), tie-break macro F1
- Threshold tuned on TRAIN-only GroupShuffleSplit val for the chosen tests model
- `best_model.joblib` stores: severity_model, severity_model_name, tests_model,
  tests_model_name, threshold, feature_list, test_list, version `"v2"`
- `predict.py` returns `severity_model` + `tests_model` names; uses saved `threshold`

**Comparison (v2):**
| Model | TrainAcc | TestAcc | Sev F1 | CV F1 | Test microF1 | Test macroF1 | MacroAct |
|-------|----------|---------|--------|-------|--------------|--------------|----------|
| DecisionTree | 0.849 | 0.746 | 0.732 | 0.742±0.036 | 0.646 | 0.337 | 0.408 |
| NaiveBayes | 0.535 | 0.518 | 0.441 | 0.469±0.018 | 0.904 | 0.744 | 0.901 |
| **RandomForest** | **0.974** | **0.885** | **0.855** | **0.861±0.014** | **0.933** | 0.722 | 0.874 |

- **Best SEVERITY:** RandomForest (macro F1 0.855)
- **Best TESTS:** RandomForest (micro F1 0.933; NB macro higher but micro lower)
- **Chosen threshold:** **0.3** (val micro F1 0.946; TEST micro @0.3 → 0.960)
- **Severe recall (TEST):** **0.714**
- Split: 1944 train / 488 test, 0 base_id overlap

**Cases a–f after v2 (threshold 0.3):**
| Case | Severity | Recommended |
|------|----------|-------------|
| a Dengue ALL | Severe 0.58 | CBC, Dengue NS1, Dengue IgM/IgG |
| b Dengue 5 | Severe 0.45 | CBC, Dengue NS1, Dengue IgM/IgG |
| c Common Cold | Mild 0.49 | CBC |
| d Heart attack | Severe 0.93 | Lipid, ECG, Troponin I |
| e Malaria 4 | Severe 0.50 | CBC, Malaria MP |
| f Typhoid 4 | Moderate 0.58 | CBC (Typhidot≈0.26 still &lt; 0.3) |

## Where we are now
**Phase 1 Steps 1–6c done (v2 bundle).** Next: Step 7 explain.py, then FastAPI.
