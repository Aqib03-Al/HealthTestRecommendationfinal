Last updated: October 18, 2026

## Phase 1 — Model (current)
- [x] Step 1–5: setup, clean, mapping, training data, train models
- [x] Step 6: src/predict.py — severity, confidence, tests, top_tests, warnings
- [x] Step 6b: sparse-symptom augmentation (AUGMENT_COPIES=8, keep 40–80%)
- [x] Step 6c: per-task model selection (v2) — superseded by v3
- [x] Step 6d: v3 protocol — select models on TRAIN GroupKFold only;
      TEST scored once; t_severe rule (Severe recall target 0.80);
      tests threshold from OOF micro F1. Bundle version "v3"
- [x] Step 7: src/explain.py — SHAP reasons for severity and each test, fallback to feature importance; priority Recommended / Likely needed / Consider
- [ ] Step 8: api/main.py — FastAPI: POST /predict, GET /health, GET /symptoms, GET /tests
- [ ] Step 9: tests/ — pytest for model and API
- [ ] Step 10: README + run_all script

## Phase 2 — .NET integration (later)
- MlRecommendationService calling FastAPI, remove rule-based service and admin rules/symptoms pages,
  seed Symptoms and MedicalTests from feature_list.json / tests.csv, add age & gender to symptom form

## Phase 3 — Enhancements (later)
- Doctor-feedback retraining (self-improvement), model versioning, more data

## Suggested next step
**Step 8 — FastAPI** so `POST /predict` returns the Step 7 fields
(`severity_explanation`, per-test `priority` / `explanation`, `consider_tests`).
