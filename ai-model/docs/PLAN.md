Last updated: October 17, 2026

## Phase 1 — Model (current)
- [x] Step 1–5: setup, clean, mapping, training data, train models (RandomForest best)
- [x] Step 6: src/predict.py — predict(payload) -> severity, confidence, tests with confidence
- [ ] Step 7: src/explain.py — reason for severity and each test (SHAP, fallback to feature importance)
- [ ] Step 8: api/main.py — FastAPI: POST /predict, GET /health, GET /symptoms, GET /tests
- [ ] Step 9: tests/ — pytest for model and API
- [ ] Step 10: README + run_all script
- [ ] Improvements (optional): class_weight balanced for severity; re-train if needed

## Phase 2 — .NET integration (later)
- MlRecommendationService calling FastAPI, remove rule-based service and admin rules/symptoms pages,
  seed Symptoms and MedicalTests from feature_list.json / tests.csv, add age & gender to symptom form

## Phase 3 — Enhancements (later)
- Doctor-feedback retraining (self-improvement), model versioning, more data

## Suggested next step
**Step 7 — explain.py** so each prediction can show *why* (needed for viva / thesis / UI trust).
Then Step 8 FastAPI wraps predict + explain.
