Last updated: October 17, 2026

## Step 1 — Project structure ✅
- Clean ai-model structure; branch ml-model; venv; raw itachi9604 data in data/raw/itchi

## Step 2 — Dataset cleaning ✅  (src/prepare_data.py: clean_raw_data)
- 4920 rows -> 304 unique rows (4616 duplicates); 41 diseases; 131 symptoms
- Outputs: data/processed/clean_dataset.csv, diseases.txt, symptoms.txt

## Step 3 — Disease mapping ✅  (data/mapping/)
- disease_profile.csv: Disease, Tests, BaseSeverity, Gender, AgeMin, AgeMax, Chronic, Notes (41 diseases)
- tests.csv: 46 tests with descriptions (medical test catalogue)

## Step 4 — Training data ✅  (src/prepare_data.py: validate_mapping, build_training_data)
- 304 x 4 augmentation = 1216 rows; synthetic age, gender, duration, intensity, frequency, conditions
- Severity = points system (config.py); Disease column dropped; base_id kept for splitting
- Class balance: Mild 443 (36.4%), Moderate 457 (37.6%), Severe 316 (26.0%)
- Outputs: training_data.csv, feature_list.json (139 features), test_list.json (46 tests)

## Step 5 — Model training ✅  (src/train.py)
- GroupShuffleSplit on base_id: 972 train / 244 test rows, 0 overlap
- Results table:
  DecisionTree  sev acc 0.795, sev F1 0.777, CV 0.810±0.025, tests microF1 0.718, macroF1 0.440
  NaiveBayes    sev acc 0.574, sev F1 0.471, CV 0.548±0.025, tests microF1 0.902, macroF1 0.740
  RandomForest  sev acc 0.873, sev F1 0.856, CV 0.859±0.030, tests microF1 0.968, macroF1 0.757
- Best: RandomForest -> models/best_model.joblib, metrics.json, reports/*.png
- Known issues: Severe recall lower (some Moderate mix-ups); tests macro F1 lowered by rare tests

## Step 6 — Prediction ✅  (src/predict.py)
- load_model() caches best_model.joblib
- predict(payload) returns:
  - severity + severity_confidence + severity_probabilities
  - recommended_tests[{test, column, confidence, predicted}] sorted by confidence
  - model_name, version
- Payload: symptoms list/dict + age, gender, duration_days, intensity, frequency, conditions
- Gender accepts Male/Female text or 0/1 (training: 1=Male, 0=Female)
- Tests included if model predicts 1 OR confidence >= TEST_CONFIDENCE_MIN (0.5)
- Demo: python -m src.predict
- Notebook: notebooks/05_predict_and_explain.ipynb — edit patient dict, run cells for severity + tests
- config: BEST_MODEL_PATH, METRICS_PATH, TEST_CONFIDENCE_MIN

## Where we are now
**Phase 1 Step 6 done.** Next: Step 7 explain.py (SHAP / feature importance), then FastAPI.
