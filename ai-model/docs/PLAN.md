Last updated: November 28, 2026

## Phase 1 — Model (current)
- [x] Step 1–5: setup, clean, mapping, training data, train models
- [x] Step 6: src/predict.py — severity, confidence, tests, top_tests, warnings
- [x] Step 6b: sparse-symptom augmentation (AUGMENT_COPIES=8, keep 40–80%)
- [x] Step 6c: per-task model selection (v2) — superseded by v3
- [x] Step 6d: v3 protocol — select models on TRAIN GroupKFold only;
      TEST scored once; t_severe cutoff (Severe recall target 0.80);
      tests threshold from OOF micro F1. Bundle version "v3"
      (backed up as best_model_v3.joblib / metrics_v3.json)
- [x] Step 6e: v4 curated data — same protocol on itachi + curated
      Bundle version "v4"; RF near-tie rule; NB pass as best_model_v4_nb.*
- [x] Step 6e-datafix: +32 curated rows (Typhoid/Paralysis/Tonsillitis/UTI),
      face_drooping, duration_overrides.csv, holdout_cases.csv (eval only).
      Version still "v4". Gap PASS 39→40; target diseases improved;
      acceptance 19/20; holdout 8/10 (H07 Malaria, H08 Dengue fail)
- [x] Step 6f: +24 diseases / +14 tests — prepare+train done (v4 overwrite;
      RF sev + RF tests). Follow-ups/red flags/UI wired (Nov 29, 2026)
- [x] Step 7: src/explain.py — SHAP reasons for severity and each test, fallback to feature importance; priority Recommended / Likely needed / Consider
- [x] Step 8: api/main.py — FastAPI: POST /predict, GET /health, GET /symptoms, GET /tests
- [ ] Step 9: tests/ — pytest for model and API
- [ ] Step 10: README + run_all script

## Phase 2 — .NET integration
- [x] MlRecommendationService calling FastAPI (the only recommendation service)
- [x] Seed existing symptom `MlFeatureName` values and upsert tests from `tests.csv`
- [x] Full **159**-symptom reseed from feature_list.json (Nov 28, 2026). Unmapped rows deactivated, not deleted
- [x] Upsert the **62** tests from tests.csv into `SeedData/ml_tests.csv` (16 names were missing, including Ultrasound KUB)
- [x] Guided assessment: age and gender on the first screen, prefilled from the profile and editable

## Cleanup after the ML flow is verified
- [x] Oct 24, 2026 — placeholder JSON engine, stub service, admin recommendation page, admin symptom editing, and the unused severity table are removed. Medical test names are read-only; only descriptions can be edited.

## Phase 3 — Enhancements (later)
- Doctor-feedback retraining (self-improvement), model versioning, more data
- Holdout H07/H08 (Malaria/Dengue control) and AC19 (H. pylori)
- Gap-scan leftovers: Malaria top3 MISS; Hep A/C/E, TB, Peptic ulcer PARTIAL

## Guided assessment ✅  (Nov 28, 2026; extended Nov 29)
- [x] One question per screen: start, symptom search, follow-ups (max 8), days, intensity, frequency, red-flag notice, review
- [x] Yes on a follow-up adds that ML feature; review and results mark follow-up symptoms
- [x] Red flags are a notice only (RF1–RF12). They do not change the prediction
- [x] Severity advice on the results page
- [x] Gender-aware follow-ups + gender-filtered symptom chips; 14 new tests seeded

## Suggested next step
Step 9 pytest; optionally add more Malaria/Dengue sparse rows if holdout controls stay weak.
