Last updated: November 28, 2026

## Step 1 — Project structure ✅
- Clean ai-model structure; branch ml-model; venv; raw itachi9604 data in data/raw/itchi

## Step 2 — Dataset cleaning ✅  (src/prepare_data.py: clean_raw_data)
- **v3:** 4920 rows -> 304 unique rows; 41 diseases; 131 symptoms → `clean_dataset.csv`
- **v4:** itachi + curated → **500** unique rows (304 itachi + 196 curated); **64** diseases; **158** symptoms
  - Outputs: `data/processed/clean_dataset_v2.csv`, diseases.txt, symptoms.txt
  - Known itachi typo aliased: `foul_smell_ofurine` → `foul_smell_of_urine`

## Step 3 — Disease mapping ✅  (data/mapping/)
- disease_profile.csv + tests.csv: **64** diseases, **62** tests (23 new diseases, 16 new tests)
- acceptance_cases.csv: 20 Pakistani cases

## Step 4 — Training data ✅ → Step 6b sparse augmentation
- AUGMENT_COPIES=8; copy 1 = all symptoms; copies 2–8 keep random 40–80% (min 3)
- **v4 rows: 4000** (500 × 8). Mild 41.4% / Moderate 37.9% / Severe 20.6%
- All 62 test columns have ≥ 20 positives

## Step 5 / 6 — Train + Predict ✅
- See Step 6d (v3) and Step 6e (v4)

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

- Best severity: **RandomForest** (leaf=2, max_depth=None)
- Best tests: **RandomForest** (leaf=2, max_depth=None)
- **Chosen t_severe = 0.40**; **tests threshold = 0.4**
- TEST Severe recall (t_severe): **0.8214**; tests micro F1 **0.969**
- Bundle backed up as `models/best_model_v3.joblib` + `metrics_v3.json`

## Step 6e — v4 curated data ✅  (Nov 1, 2026)
Same protocol as v3 on itachi + curated data. Bundle version **v4**.

**Data:** 500 clean rows × 8 = 4000 training rows; 64 diseases; 158 symptoms; 62 tests.
Split: 3200 train / 800 test, 0 base_id overlap.

**CV (TRAIN only):**
| Model | Sev CV macro F1 | Tests CV micro F1 | Tests CV macro F1 |
|-------|-----------------|-------------------|-------------------|
| DecisionTree | 0.731 ± 0.031 | 0.660 ± 0.017 | 0.441 ± 0.020 |
| NaiveBayes | 0.487 ± 0.022 | 0.872 ± 0.010 | 0.822 ± 0.010 |
| RandomForest | **0.843 ± 0.015** | **0.872 ± 0.020** | 0.745 ± 0.040 |

### Step 6e-fix — RF near-tie rule ✅  (Nov 1, 2026)
If best CV score − RF CV score **&lt; 0.005**, choose **RandomForest** (TreeSHAP + calibration).
NB-only first pass backed up as `best_model_v4_nb.joblib` / `metrics_v4_nb.json`.

- Best severity: **RandomForest** — highest CV severity macro F1
- Best tests: **RandomForest** — near-tie vs NB (gap **0.0003**: NB 0.8719 vs RF 0.8716)
- OOF t_severe: **0.40**; OOF tests threshold: **0.3** (micro F1 0.929)

**TEST once (RF tests):**
| metric | argmax | t_severe=0.40 |
|--------|--------|----------------|
| accuracy | 0.8488 | 0.8350 |
| macro F1 | 0.8436 | 0.8289 |
| Severe recall | 0.8187 | **0.8626** |

- Tests @ 0.3: micro F1 **0.954**, macro F1 **0.861**, active-label macro F1 0.954,
  Hamming 0.0037, subset acc 0.831 (6 tests had 0 positives in TEST)

**v3 vs v4-NB vs v4 (RF):**
| metric | v3 | v4-NB | v4 |
|--------|----|-------|----|
| Best tests | RandomForest | NaiveBayes | RandomForest |
| tests_threshold | 0.4 | 0.5 | **0.3** |
| TEST Severe recall | 0.821 | 0.863 | **0.863** |
| TEST tests micro F1 | 0.969 | 0.838 | **0.954** |
| TEST tests macro F1 | 0.788 | 0.750 | **0.861** |

**Per-test F1** (`reports/per_test_f1_v4.csv`): avg original (active) **0.962**, new **0.934**.
Zero-positive in TEST: Troponin I, Anti-HDV, HAV IgM, Proctoscopy, Pus Culture, Venous Doppler Ultrasound.
Worst active: Skin Examination 0.640, Measles IgM 0.667, Throat Swab Culture 0.714.

**Acceptance:** **19/20** (AC19 Acidity/Peptic ulcer FAIL — missing H. pylori Test) → `reports/acceptance_v4.txt`

TreeSHAP explanations differ per test (e.g. dengue-5: CBC ≠ Dengue NS1 reasons).

## Step 6e-datafix — gap-scan weak spots ✅  (Nov 1, 2026)  version still **v4**
Backup: `best_model_before_fix.joblib`, `metrics_before_fix.json`, `gap_scan_before_fix.txt`.

**Inputs:** +32 curated rows (Typhoid, Paralysis, Tonsillitis, UTI); `face_drooping` weight;
`duration_overrides.csv` (21 diseases); holdout_cases.csv (10 cases, never for train/tune).

**Data after prepare:** 532 clean (304 itachi + 228 curated); **159** symptoms; 64 diseases; 62 tests;
training rows **4256**. Duration overrides applied when present.

**TEST metrics before → after fix:**
| metric | before_fix | after |
|--------|--------------|-------|
| TEST acc (argmax) | 0.849 | **0.898** |
| TEST macro F1 (t_severe) | 0.829 | **0.881** |
| Severe recall (TEST) | 0.863 | **0.885** |
| Tests micro F1 | **0.954** | 0.920 |
| Tests macro F1 | 0.861 | **0.865** |
| t_severe / tests thr | 0.40 / 0.3 | **0.45** / 0.3 |

**Gap scan (52 High-priority cases):**
| | before | after |
|--|--------|-------|
| PASS / PARTIAL / MISS | 39 / 12 / 1 | **40 / 11 / 1** |
| Typhoid | top3=MISS, complaint=PARTIAL | top3=PARTIAL, **complaint=PASS** |
| Paralysis | complaint=PARTIAL | **both PASS** |
| Tonsillitis | complaint=PARTIAL | **both PASS** |
| UTI | complaint=PARTIAL | **both PASS** |

New gap-scan miss after retrain: Malaria top3=MISS (MP=0.186). Also PARTIAL on Hep C/E, Hypertension, Iron anemia complaint, Peptic ulcer top3, TB top3, hepatitis A.

**Acceptance:** still **19/20** (AC19 H. pylori FAIL).
**Holdout (never trained on):** **8/10** — FAIL H07 Malaria control (MP=0.184), H08 Dengue control (NS1=0.135).

**Cases a–f** (threshold 0.3, t_severe 0.45):
| Case | Severity | Recommended |
|------|----------|-------------|
| a Dengue ALL | Severe 0.63 | CBC, Dengue NS1, Dengue IgM/IgG |
| b Dengue 5 | Severe 0.47 | CBC, Dengue NS1, Dengue IgM/IgG |
| c Common Cold | Mild 0.57 | CBC |
| d Heart attack | Severe 0.95 | Lipid, ECG, Troponin I |
| e Malaria 4 | Severe 0.55 | CBC, Malaria MP |
| f Typhoid 4 | Moderate 0.58 | CBC (Blood Culture/Typhidot below cutoff) |

## Checkpoint — core model version 1 ✅  (Oct 18, 2026)
Saved on branch `ml-model`. First complete, defensible model (v3).

## Step 7 — Explanations + test priority ✅  (Oct 18, 2026)
`src/explain.py` — SHAP for tree models; feature-importance / present-symptom fallback
(needed for v4 NaiveBayes tests). Priority bands unchanged.

## Step 8 — FastAPI service ✅  (Oct 18, 2026; checked Nov 1 for v4)
| Endpoint | Purpose |
|----------|---------|
| `POST /predict` | Severity + tests + explanations |
| `GET /symptoms` | **159** symptoms from feature_list (v4 + face_drooping) |
| `GET /tests` | **62** tests from tests.csv |
| `GET /health` | `{status, version: v4, severity_model: RandomForest, tests_model: RandomForest}` |

## Phase 2 — ASP.NET ML integration ✅  (Oct 18, 2026)
MVC app → `MlRecommendationService` → FastAPI. Still points at localhost:8000.

## Cleanup — placeholder engine removed ✅  (Oct 24, 2026)

## Guided assessment — patient wizard ✅  (Nov 28, 2026)
Ada-style one-question flow in the MVC app. No LLM. Model and `POST /predict` contract unchanged.

- Symptoms seeded from `feature_list.json`: **159** active (context columns excluded). Rows with no ML name are deactivated, not deleted.
- Follow-ups and red flags loaded from `follow_up_questions.csv` (87) and `red_flags.csv` (9). **0 CSV rows skipped** (every feature name is in the 159).
- Wizard state is on `UserSessions` plus `SessionSymptoms` (selected vs follow-up). Old `UserResponses` still open history, doctor review, and PDFs.
- Migration `20261128085941_GuidedAssessment` adds nullable session columns and `SessionSymptoms` only.
- Results advice: Mild = managed at home, Moderate = see a doctor, Severe = seek emergency care.
- Checked with FastAPI v4: fever + pain behind the eyes + bleeding gums → RF7 and Dengue NS1 / Dengue IgM/IgG; burning urination + blood in urine + flank pain → Urine RE and Ultrasound KUB; chest pain + breathlessness → RF1.

## Step 6f — +24 diseases / +14 tests expansion ⏳  (Nov 29, 2026)  version still **v4**
Data paste validated; `prepare_data.py` now accepts strict Gender `Male`/`Female`.
**Data:** 703 clean; **88** diseases; **205** symptoms; **76** tests; **5624** rows.

### Step 6f-tests — force tree tests model ✅
`train.py` restricts tests selection to DecisionTree/RandomForest (NB still in CV
table). Note in metrics: RF chosen for SHAP; NB CV micro was **0.0083** higher.
OOF retuned tests_threshold=**0.3**. Severity unchanged (RF, t_severe=0.45).

| metric | NB tests (interim) | **RF tests (now)** |
|--------|--------------------|--------------------|
| Tests micro F1 | 0.852 | **0.930** |
| Tests macro F1 | 0.773 | **0.860** |
| Acceptance | 20/20 | **20/20** (19 PASS + 1 PASS-CONSIDER) |
| Holdout | 9/10 | **8/10** (FAIL H07 Malaria, H08 Dengue) |
| Gap scan | 33/13/6 | **39 / 10 / 3** |
| New diseases check | 24/24 | **20/24** (FAIL BPH, Gout, Osteoporosis, Eczema) |

Severity analysis (report only): `reports/severity_analysis.txt`.
TEST Severe→Moderate=42; worst OOF: Prostatitis, Measles, PID, Pneumonia, Hep B
(all BaseSeverity=Moderate). New BaseSeverity=Severe diseases (Angina/HF/Appendicitis/
pancreatitis) are 100% Severe labels — not a label-generation issue.

## Step 6f wiring — follow-ups / red flags / UI / tests ✅  (Nov 29, 2026)
- Appended `follow_up_questions_new.csv` → **149** follow-ups; added `gender` column (Any/Male/Female).
- Guided assessment filters follow-ups and symptom chips by patient gender.
- Appended RF10–RF12 (chest radiating / pelvic+fever / swollen jaw+breathlessness).
- Body-map regions updated for new symptoms; male/female-only chip lists.
- Seeded **14** new tests into `SeedData/ml_tests.csv` (76 total), same upsert as Ultrasound KUB.
- Catalogue: **205** symptoms; **0** CSV rows skipped.

## Where we are now
**Model v4 (RF+RF) + end-to-end wiring.** Severity recall still low (0.782); optional
fixes not applied. Next: Step 9 pytest / holdout control rows.
