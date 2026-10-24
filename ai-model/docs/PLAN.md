Last updated: October 24, 2026

## Phase 1 — Model (current)
- [x] Step 1–5: setup, clean, mapping, training data, train models
- [x] Step 6: src/predict.py — severity, confidence, tests, top_tests, warnings
- [x] Step 6b: sparse-symptom augmentation (AUGMENT_COPIES=8, keep 40–80%)
- [x] Step 6c: per-task model selection (v2) — superseded by v3
- [x] Step 6d: v3 protocol — select models on TRAIN GroupKFold only;
      TEST scored once; t_severe cutoff (Severe recall target 0.80);
      tests threshold from OOF micro F1. Bundle version "v3"
- [x] Step 7: src/explain.py — SHAP reasons for severity and each test, fallback to feature importance; priority Recommended / Likely needed / Consider
- [x] Step 8: api/main.py — FastAPI: POST /predict, GET /health, GET /symptoms, GET /tests
- [ ] Step 9: tests/ — pytest for model and API
- [ ] Step 10: README + run_all script

## Phase 2 — .NET integration
- [x] MlRecommendationService calling FastAPI (the only recommendation service)
- [x] Seed existing symptom `MlFeatureName` values and upsert tests from `tests.csv`
- [ ] Full 131-symptom reseed from feature_list.json
- [ ] Add age and gender on the symptom form for every patient (gender is required on Review only when the profile is empty)

## Cleanup after the ML flow is verified
- [x] Oct 24, 2026 — placeholder JSON engine, stub service, admin recommendation page, admin symptom editing, and the unused severity table are removed. Medical test names are read-only; only descriptions can be edited.

## Phase 3 — Enhancements (later)
- Doctor-feedback retraining (self-improvement), model versioning, more data

## Suggested next step
**131-symptom reseed**, then Step 9 pytest for the Python API.
