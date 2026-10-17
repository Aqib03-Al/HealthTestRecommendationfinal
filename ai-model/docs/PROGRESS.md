Last updated: October 17, 2026

## Step 1 — Project structure ✅
- Clean ai-model structure; branch ml-model; venv; raw itachi9604 data in data/raw/itchi

## Step 2 — Dataset cleaning ✅  (src/prepare_data.py: clean_raw_data)
- 4920 rows -> 304 unique rows (4616 duplicates); 41 diseases; 131 symptoms
- Outputs: data/processed/clean_dataset.csv, diseases.txt, symptoms.txt

## Step 3 — Disease mapping ✅  (data/mapping/)
- disease_profile.csv: Disease, Tests, BaseSeverity, Gender, AgeMin, AgeMax, Chronic, Notes (41 diseases)
- tests.csv: 46 tests with descriptions (medical test catalogue)

## Step 4 — Training data ✅ → updated in Step 6b (sparse augmentation)
- See Step 6b below for current row counts / keep-rate settings

## Step 5 — Model training ✅ → re-run in Step 6b
- See Step 6b for current metrics / best model

## Step 6 — Prediction ✅  (src/predict.py)
- predict(payload) returns severity, confidence, probabilities, recommended_tests,
  **top_tests** (top 5 probs even below threshold), **warnings** (unknown symptoms),
  test_threshold, model_name, version (plain Python types only)
- Uses saved `test_threshold` from best_model.joblib when present
- check_cases.py: 6 fixed cases from clean_dataset.csv
- reports/check_before.txt (pre-fix) and reports/check_after.txt (post-fix)

## Step 6b — Sparse-symptom augmentation fix ✅  (Oct 17, 2026)
**Problem:** Real patients report 3–6 symptoms, but training rows kept almost all disease symptoms
(only dropped 1). Dengue-like 5-symptom case recommended only CBC (Dengue NS1 / IgM at ~0.37).

**Data fix (config + prepare_data):**
- AUGMENT_COPIES=8, KEEP_SYMPTOM_MIN=0.4, KEEP_SYMPTOM_MAX=0.8, MIN_SYMPTOMS=3
- Copy 1 = all symptoms; copies 2–8 = random 40–80% keep (min 3)
- Severity points computed AFTER symptom reduction
- Rows: **2432** (304 × 8). Severity: Mild 920 (37.8%), Moderate 988 (40.6%), Severe 524 (21.5%)
- All 46 test columns have ≥ 20 positives

**Train fix (train.py):**
- GroupShuffleSplit on base_id: 1944 train / 488 test, 0 overlap
- class_weight="balanced" on DecisionTree + RandomForest (severity and tests)
- Report train vs test severity accuracy; tests macro F1 + macro F1 on labels with ≥1 positive in eval
- Threshold tuned on TRAIN-only val split (candidates 0.2/0.3/0.4/0.5) → **chosen 0.5**
- Never used test set to pick threshold

**Comparison (after fix):**
| Model | TrainAcc | TestAcc | Sev F1 | CV F1 | Test microF1 | Test macroF1 | MacroAct | Score |
|-------|----------|---------|--------|-------|--------------|--------------|----------|-------|
| DecisionTree | 0.849 | 0.746 | 0.732 | 0.742±0.036 | 0.390 | 0.211 | 0.256 | 0.472 |
| NaiveBayes | 0.535 | 0.518 | 0.441 | 0.469±0.018 | 0.904 | 0.744 | 0.901 | **0.592** |
| RandomForest | 0.974 | 0.885 | 0.855 | 0.861±0.014 | 0.298 | 0.147 | 0.178 | 0.501 |

- **Best model: NaiveBayes** (by (sev macro F1 + tests macro F1) / 2)
- Chosen test_threshold: **0.5**
- Best Severe recall (TEST): **1.000**
- Note: RF severity is stronger, but multi-label tests + class_weight=balanced hurt RF/DT test F1;
  NB wins on the agreed selection rule. 8 tests had 0 positives in the holdout eval set.

**Case check before → after (recommended highlights):**
| Case | Before | After |
|------|--------|-------|
| a Dengue ALL | CBC + Dengue NS1/IgM | CBC + Dengue NS1/IgM |
| b Dengue 5 symptoms | CBC only (NS1≈0.37) | **CBC + Dengue NS1 + Dengue IgM/IgG** |
| c Common Cold | CBC | CBC |
| d Heart attack | Lipid + ECG + Troponin | Troponin + ECG + Lipid (+ Chest X-Ray) |
| e Malaria 4 | CBC only (MP≈0.40) | **CBC + Malaria MP** |
| f Typhoid 4 | CBC only (Typhidot≈0.15) | CBC (Typhidot≈0.19 still below 0.5) |

## Where we are now
**Phase 1 Steps 1–6 (+ sparse augmentation fix) done.**  
Next: Step 7 explain.py (SHAP / feature importance), then FastAPI.
