Last updated: October 24, 2026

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

## Step 6d — v3 selection protocol ✅  (Oct 18, 2026)
TEST is no longer used to pick the model. Selection is 5-fold GroupKFold on TRAIN
(base_id). class_weight="balanced" only on DT/RF severity. RF grid:
min_samples_leaf {2, 4} × max_depth {None, 20}, n_estimators=200.

**CV (TRAIN only):**
| Model | Sev CV macro F1 | Tests CV micro F1 | Tests CV macro F1 |
|-------|-----------------|-------------------|-------------------|
| DecisionTree | 0.731 ± 0.031 | 0.697 ± 0.012 | 0.517 ± 0.027 |
| NaiveBayes | 0.471 ± 0.012 | 0.909 ± 0.007 | 0.868 ± 0.014 |
| **RandomForest** | **0.860 ± 0.007** | **0.930 ± 0.009** | 0.838 ± 0.009 |

- Best severity: **RandomForest** (highest CV macro F1). Params: leaf=2, max_depth=None
- Best tests: **RandomForest** (highest CV micro F1). Params: leaf=2, max_depth=None
- OOF t_severe grid: 0.20→recall 0.986 / F1 0.699; 0.25→0.957 / 0.759; 0.30→0.930 / 0.794;
  0.35→0.900 / 0.826; **0.40→0.866 / 0.846**; 0.45→0.789 / 0.853; 0.50→0.725 / 0.851
- **Chosen t_severe = 0.40** (highest t with OOF Severe recall ≥ 0.80)
- OOF tests thresholds: 0.2→0.921, 0.3→0.964, **0.4→0.966**, 0.5→0.930. **Chosen 0.4**

**TEST once (after refit on full TRAIN):**
| metric | argmax | t_severe=0.40 |
|--------|--------|----------------|
| accuracy | 0.8852 | 0.8852 |
| macro precision | 0.8610 | 0.8564 |
| macro recall | 0.8495 | 0.8696 |
| macro F1 | 0.8545 | 0.8606 |
| Severe recall | 0.7143 | **0.8214** |

- Severity train acc (argmax) 0.9738 vs test acc 0.8852 (gap 0.0885)
- Tests @ 0.4: micro F1 0.969, macro F1 0.788, active-label macro F1 0.953,
  Hamming 0.0029, subset acc 0.918 (8 tests had 0 positives in TEST)
- Bundle `models/best_model.joblib` version **v3**

**Cases a–f** (`reports/check_after.txt`, tests threshold 0.4, t_severe 0.4):
| Case | Severity | Recommended |
|------|----------|-------------|
| a Dengue ALL | Severe 0.58 | CBC, Dengue NS1, Dengue IgM/IgG |
| b Dengue 5 | Severe 0.45 | CBC, Dengue NS1, Dengue IgM/IgG |
| c Common Cold | Mild 0.49 | CBC |
| d Heart attack | Severe 0.93 | Lipid, ECG, Troponin I |
| e Malaria 4 | Severe 0.50 | CBC, Malaria MP |
| f Typhoid 4 | Moderate 0.58 | CBC (Typhidot 0.26 < 0.4) |

## Checkpoint — core model version 1 ✅  (Oct 18, 2026)
Saved on branch `ml-model`. This is the first complete, defensible model:
- Data: 304 unique rows × 8 sparse copies = 2432 rows; Disease not used as a feature
- Selection: TRAIN GroupKFold only; TEST scored once
- Bundle v3: RandomForest for severity and tests (leaf=2, max_depth=None)
- t_severe=0.40 (TEST Severe recall 0.82); tests cutoff=0.40 (TEST micro F1 0.97)
- Predict + notebooks 04 and 05 show these results
- Not in git: models/*.joblib, reports/, data/processed/, venv

## Step 7 — Explanations + test priority ✅  (Oct 18, 2026)
`src/explain.py` loads the v3 bundle once and caches one `shap.TreeExplainer` per forest (shap 0.51). No retrain.

**SHAP shapes (one row):**
- Severity: `(1, 139, 3)` in `classes_` order Mild, Moderate, Severe. Reasons use the predicted class.
- Tests: `(1, 139, 92)` = 46 outputs × 2 classes. Class 1 of test `i` is column `i * 2 + 1`.
- Multi-output node values are normalized across all 92 columns, so those SHAP numbers are about `1/46` of the probability. Sign and rank are unchanged. Checked: ECG `sum(shap)+base` × 46 ≈ 0.89, matching `predict_proba`.

**Reason selection:** top 3 features with positive SHAP that the patient has (symptom = 1, or age / duration / intensity / frequency > 0, or `has_*` = 1). Absent symptoms are never a reason. `gender` / `is_female` are skipped. If SHAP fails or nothing qualifies, fallback is the patient's present symptoms ranked by that model's `feature_importances_`.

**New predict fields** (existing fields kept):
- `severity_reasons`, `severity_explanation` — e.g. "Severe because of intensity 8/10, high fever and joint pain."
- Each recommended test: `reasons`, `explanation` ("Recommended because of ..."), `priority`
  - **Recommended** if probability >= 0.8
  - **Likely needed** if probability >= tests threshold (0.4)
- `consider_tests`: 0.2 <= probability < 0.4, with `name`, `probability`, `priority` "Consider", `reasons`, `explanation`

**Timing** (`reports/check_explain.txt`, full `predict()` call):
| Case | seconds |
|------|---------|
| a (also loads the joblib bundle and builds both explainers) | 7.019 |
| b | 0.435 |
| c | 0.348 |
| d | 0.438 |
| e | 0.445 |
| f | 0.461 |

After the explainers exist, a repeat call on the same row is about 0.21 s.

**Cases a–f explanations** (same severity and recommended tests as Step 6d):
| Case | Severity sentence | Priority notes |
|------|-------------------|----------------|
| a Dengue ALL | Severe because of intensity 8/10, vomiting and joint pain. | CBC 0.987, Dengue NS1 0.915, Dengue IgM/IgG 0.915, all Recommended |
| b Dengue 5 | Severe because of intensity 8/10, high fever and joint pain. | CBC Recommended 0.921; NS1 and IgM/IgG Likely needed 0.584 |
| c Common Cold | Mild because of intensity 3/10, continuous sneezing and age 30. | CBC Recommended 0.856 |
| d Heart attack | Severe because of intensity 9/10, breathlessness and sweating. | Lipid, ECG, Troponin I all Recommended |
| e Malaria 4 | Severe because of intensity 8/10, vomiting and sweating. | CBC Recommended 0.885; MP Likely needed 0.523 |
| f Typhoid 4 | Moderate because of chills, high fever and age 30. | CBC Recommended 0.928. Blood Culture and Typhidot are Consider at 0.257 |

Chart for the notebook sample (dengue 5, Severe): `reports/shap_example_severity.png`.

## Step 8 — FastAPI service ✅  (Oct 18, 2026)
`api/main.py` — load model + SHAP explainers once at startup, warm-up predict, then serve:

| Endpoint | Purpose |
|----------|---------|
| `POST /predict` | Severity + tests + explanations (full `predict()` JSON) |
| `GET /symptoms` | 131 symptoms `{name, display_name}` from feature_list |
| `GET /tests` | 46 tests from `data/mapping/tests.csv` |
| `GET /health` | `{status, version, severity_model, tests_model}` |

**Request contract** (`PredictRequest`, snake_case for .NET): `symptoms`, `age` 1–120,
`gender` male|female, `duration_days` 0–365, `intensity` 1–10, `frequency` 0|1|2 (default 1),
`conditions` ⊂ {diabetes, hypertension, asthma} → mapped to `has_*` flags.

**Input reach check** (`src/check_inputs.py`, same heart-attack symptoms):
- age 25, no conditions → Severe probs `{Mild: 0.0127, Moderate: 0.2211, Severe: 0.7662}`
- age 75, hypertension+diabetes → `{Mild: 0.0057, Moderate: 0.0524, Severe: 0.9419}`
- Probabilities differ → age / conditions reach the model (no `predict.py` fix needed).

**Smoke (TestClient):** health 200 v3/RF/RF; symptoms 131; tests 46; dengue predict 200
(Severe 0.4417, CBC Recommended, Dengue NS1/IgM Likely needed); intensity=15 → 422.

Docs: `docs/API.md`. Run: `uvicorn api.main:app --port 8000 --reload`

## Phase 2 — ASP.NET ML integration ✅  (Oct 18, 2026)
The MVC app calls `http://localhost:8000` through `MlRecommendationService` only.

- `Symptoms.MlFeatureName` set for the 10 seeded symptoms (Fever → `high_fever`, Sore Throat → `throat_irritation`, Nausea → `nausea`, Shortness of Breath → `breathlessness`)
- 46 tests from `tests.csv` upserted by name; existing rows left as they were
- Results store severity confidence, explanation, model version, full JSON, plus per-test probability and priority
- If FastAPI is down, the review page shows "The analysis service is currently unavailable. Please try again." and the session stays open

**Live check** (Headache + Fever + Back Pain, age 42, male, diabetes, intensity 7, duration 4, frequency Sometimes):
- SeverityResult session 5: Severe, confidence 0.4751, version v3
- Explanation: "Severe because of intensity 7/10, existing diabetes and high fever."
- CBC Recommended 0.9569; Dengue NS1 and Dengue IgM/IgG Consider 0.3855
- Unreachable API: session 6 stayed `IsSubmitted = false` with no SeverityResult

## Cleanup — placeholder engine removed ✅  (Oct 24, 2026)
The web app now has one recommendation path: `IRecommendationService` → `MlRecommendationService` → FastAPI. Removed the JSON placeholder service, the unused stand-in service, the admin recommendation page, admin symptom add/edit screens, and the unused severity table (migration `20261024062842`).

Admin sidebar: Dashboard, Medical Tests, User Logs, Settings, Profile. Medical test names stay read-only; only descriptions can be edited. Doctor review shows `ML model (v3)` from `SeverityResult.ModelVersion`, or `ML model` when that field is empty.

If FastAPI is down, the review page shows "The analysis service is currently unavailable. Please try again." and the session stays unsubmitted.

## Where we are now
**Model v3 is served by FastAPI and is the only recommendation engine in the MVC app.** Next: reseed all 131 symptoms, then Step 9 pytest.
