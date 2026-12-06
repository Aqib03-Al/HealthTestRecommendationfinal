# Thesis facts (from code / data files only)

Generated from the repository as of 2026-12-01. Unverified or missing items are marked **NOT FOUND**. No application code was modified for this document.

Sources heavily used: `ai-model/models/metrics.json`, `ai-model/src/{config,train,prepare_data,predict,explain}.py`, `ai-model/api/main.py`, `ai-model/reports/*`, `ai-model/data/processed/*`, `HealthTestRecommendation.Web/**`, `HealthTestRecommendation.Tests/**`.

---

## 1. Dataset & ML

### 1.1 Raw / clean dataset sizes

| Source | Raw rows | Unique rows in `clean_dataset_v2.csv` |
|--------|----------|----------------------------------------|
| itachi (`data/raw/itchi/dataset.csv`) | 4920 | 304 |
| curated (`data/Curated/curated_dataset.csv`) | 399 | 399 |
| **Combined clean** | — | **703** (`source`: itachi 304 + curated 399) |

| Quantity | Value | Evidence |
|----------|-------|----------|
| Diseases | 88 | `diseases.txt`, `Disease.nunique()` on clean file |
| Symptoms (features) | 205 | `symptoms.txt` / `AssessmentCatalog` |
| Tests | 76 | `tests.csv`, `test_list.json` |
| Rows after augmentation | 5624 | `training_data.csv` (`AUGMENT_COPIES=8` → 703×8) |
| Train rows / test rows | 4496 / 1128 | `GroupShuffleSplit(test_size=0.2, random_state=42)` on `base_id` (recomputed to match `train.py`) |
| Input features | **213** = 205 symptoms + `age`, `gender`, `duration_days`, `intensity`, `frequency`, `has_diabetes`, `has_hypertension`, `has_asthma` | `feature_list.json` |

Notes:

- Folder on disk for Kaggle source is `data/raw/itchi` (config comments: itachi9604).
- Dedup keeps first match (itachi preferred over curated) on Disease + symptom pattern (`prepare_data.clean_raw_data`).

### 1.2 Split / selection protocol

| Setting | Value | File |
|---------|-------|------|
| Holdout split | `GroupShuffleSplit`, `test_size=0.2`, `random_state=42`, groups=`base_id` | `train.py` |
| CV | `GroupKFold`, `n_splits=5` (deterministic; no `random_state`) | `train.py` (`N_CV_SPLITS=5`) |
| `t_severe` (saved) | **0.45** | `metrics.json` |
| `t_severe` selection rule | Highest `t_severe` with OOF Severe recall ≥ 0.80; tie-break macro F1 | `metrics.json` / `train.py` (`SEVERE_RECALL_TARGET=0.80`) |
| `tests_threshold` (saved) | **0.3** | `metrics.json` |
| Tests threshold grid | 0.2, 0.3, 0.4, 0.5 (OOF micro F1) | `train.py` |
| Severity model selection | Highest CV severity macro F1 on TRAIN GroupKFold | `metrics.json` |
| Tests model selection | Highest CV tests micro F1 among **tree models only** (`DecisionTree`, `RandomForest`); tie-break CV macro F1; NB reported in CV but excluded for TreeSHAP | `metrics.json` / `train.py` |
| Near-tie margin (code) | If best − RF &lt; 0.005 choose RF (`RF_NEAR_TIE_MARGIN`) | `train.py` (present; current v4 selection is tree-pool + SHAP note) |

**Selected models (bundle v4):**

| Task | Model | Why (`metrics.json`) |
|------|-------|----------------------|
| Severity | RandomForest | highest CV severity macro F1 on TRAIN GroupKFold (mean 0.8564) |
| Tests | RandomForest | highest CV tests micro F1 among tree models; note: “NaiveBayes CV micro F1 was 0.0083 higher” but NB excluded for TreeSHAP |

RF params (chosen): `n_estimators=200`, severity/tests `min_samples_leaf=2`, `max_depth=null`.

### 1.3 Metrics — CV (all three models)

From `ai-model/models/metrics.json` → `cv`:

| Model | Sev CV macro F1 (mean ± std) | Tests CV micro F1 | Tests CV macro F1 | Chosen sev / tests |
|-------|------------------------------|-------------------|-------------------|--------------------|
| DecisionTree | 0.7246 ± 0.0084 | 0.6133 ± 0.0233 | 0.4121 ± 0.0389 | no / no |
| NaiveBayes | 0.6217 ± 0.0286 | 0.8645 ± 0.0094 | 0.7819 ± 0.0147 | no / no |
| RandomForest | 0.8564 ± 0.0146 | 0.8562 ± 0.0102 | 0.7270 ± 0.0123 | **yes / yes** |

### 1.4 Metrics — TEST set

`metrics.json` stores **final TEST scores only for the selected RandomForest models** (not per-model TEST tables for DT/NB).

**RandomForest — severity (TEST)**

| Protocol | accuracy | macro precision | macro recall | macro F1 | Severe recall |
|----------|----------|-----------------|--------------|----------|---------------|
| argmax | 0.8652 | 0.8532 | 0.8476 | 0.8502 | 0.7867 |
| `t_severe=0.45` rule | 0.8582 | 0.8442 | 0.8404 | 0.8421 | **0.7820** |

**RandomForest — tests (TEST)** @ threshold 0.3

| micro F1 | macro F1 | hamming loss | subset accuracy | zero-positive labels in eval |
|----------|----------|--------------|-----------------|------------------------------|
| 0.9297 | 0.8598 | 0.00435 | 0.7952 | 5 (71 with positives) |

| Model | TEST severity metrics | TEST tests metrics |
|-------|----------------------|--------------------|
| DecisionTree | **NOT FOUND** in `metrics.json` | **NOT FOUND** in `metrics.json` |
| NaiveBayes | **NOT FOUND** in `metrics.json` | **NOT FOUND** in `metrics.json` |
| RandomForest | See tables above | See table above |

### 1.5 Acceptance / holdout / new diseases / gap scan

| Check | Score | Detail | Report |
|-------|-------|--------|--------|
| Acceptance | **20/20** | PASS=19, PASS-CONSIDER=1 (AC03), FAIL=0 | `reports/acceptance_v4.txt` |
| Holdout | **8/10** | Failed IDs: **H07**, **H08** (Malaria MP / Dengue NS1) | `reports/holdout_results.txt` |
| New diseases | **20/24** | FAIL: BPH, Gout, Osteoporosis, Eczema | `reports/new_diseases_check.txt` |
| Gap scan | **PASS=39 / PARTIAL=10 / MISS=3** (52 cases) | MISS: Dengue top3, Malaria top3, Typhoid top3 | `reports/gap_scan.txt` |

### 1.6 Severity label generation (points system)

From `config.py` + `prepare_data._compute_severity_label`:

1. Start with base disease severity points: Mild=0, Moderate=3, Severe=6.
2. Intensity: ≥8 → +2; 5–7 → +1.
3. Duration: if not chronic and days &gt; 14 → +1.
4. Age: ≤5 or ≥65 → +1.
5. Conditions (diabetes / hypertension / asthma): +1 each, capped at +2.
6. Symptom-weight sum ≥ 30 → +1.
7. Label: points ≤2 Mild; ≤5 Moderate; else Severe.

Synthetic demographics on augmented rows use ranges in `config.py` (acute/chronic duration, intensity by base severity, etc.).

### 1.7 Explanations & priority tiers

- **SHAP:** `shap.TreeExplainer` on the saved tree models (`src/explain.py`); top-3 positive contributions the patient actually has; fallback to present-symptom feature importance.
- **Severity sentence:** `"{label} because of A, B and C."` (`reason_sentence`).
- **Priority** (`predict._priority_label` + consider band):

| Band | Rule |
|------|------|
| Recommended | probability ≥ **0.8** |
| Likely needed | probability ≥ saved `tests_threshold` (currently **0.3**) and &lt; 0.8 |
| Consider | **0.2 ≤** probability **&lt;** tests_threshold |

---

## 2. ML API (FastAPI)

File: `ai-model/api/main.py`. Model bundle loads at startup; one warm-up `/predict` runs.

### 2.1 Endpoints

| Method | Path | Purpose |
|--------|------|---------|
| GET | `/health` | status, version, severity_model, tests_model |
| GET | `/symptoms` | catalogue of ML symptom features (excludes context columns) |
| GET | `/tests` | catalogue from `tests.csv` |
| POST | `/predict` | severity + tests + explanations |

### 2.2 Example `/predict` request / response (shortened)

Request (schema example in `PredictRequest`):

```json
{
  "symptoms": ["high_fever", "headache", "joint_pain", "pain_behind_the_eyes", "skin_rash"],
  "age": 25,
  "gender": "male",
  "duration_days": 4,
  "intensity": 8,
  "frequency": 1,
  "conditions": []
}
```

Live response sample (2026-12-01, local v4 RF+RF):

```json
{
  "severity": "Severe",
  "severity_confidence": 0.4794,
  "severity_explanation": "Severe because of high fever, headache and joint pain.",
  "severity_probabilities": { "Mild": 0.0281, "Moderate": 0.4926, "Severe": 0.4794 },
  "recommended_tests": [
    { "test": "CBC", "probability": 0.9872, "priority": "Recommended", "reasons": ["headache", "high fever", "joint pain"] },
    { "test": "Dengue NS1 Antigen", "probability": 0.692, "priority": "Likely needed", "reasons": ["headache", "high fever", "joint pain"] }
  ],
  "version": "v4",
  "severity_model": "RandomForest",
  "tests_model": "RandomForest",
  "t_severe": 0.45,
  "tests_threshold": 0.3
}
```

### 2.3 Latency (measured locally, 50 calls after warm-up)

| Endpoint | Average (ms) | Min | Max | Notes |
|----------|--------------|-----|-----|-------|
| POST `/predict` | **5172.77** | 3139.84 | 15702.53 | SHAP explanations included |
| GET `/symptoms` | **5.82** | 2.59 | 9.65 | |

Host: `http://127.0.0.1:8000`, health reported `version=v4`, RF/RF.

---

## 3. Web app

Stack: ASP.NET Core MVC **net8.0**, EF Core SQL Server, session auth, Bootstrap 5.3.3 layouts.

### 3.1 EF entities / tables

From `Core/Entities.cs` + `AppDbContextModelSnapshot` (ProductVersion 8.0.11).

#### Users

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| Name | nvarchar(200) | required |
| Email | nvarchar(256) | required, unique index |
| PasswordHash | nvarchar(500) | required |
| Age | int? | nullable |
| Gender | nvarchar(50)? | nullable |
| PreExistingConditions | nvarchar(2000)? | nullable |
| Role | int (enum) | required |
| CreatedAt | datetime2 | required |
| LastLoginAt | datetime2? | nullable |

Relationships: `User` 1—* `UserSessions`.

#### Symptoms

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| Name | nvarchar(200) | required |
| MlFeatureName | nvarchar(100)? | nullable |
| Category | nvarchar(100)? | nullable |
| IsActive | bit | required |
| DisplayOrder | int | required |

Relationships: `Symptom` 1—* `Questions`; *—* via `SessionSymptoms`.

#### Questions

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| SymptomId | int | FK → Symptoms, cascade |
| QuestionText | nvarchar(500) | required |
| QuestionType | nvarchar(100) | required |
| OrderIndex | int | required |
| OptionsJson | nvarchar(2000)? | nullable |
| IsActive | bit | required |

#### MedicalTests

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| Name | nvarchar(200) | required |
| Description | nvarchar(1000)? | nullable |
| Category | nvarchar(max)? | nullable |
| IsActive | bit | required |

#### UserSessions

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| UserId | int | FK → Users |
| StartedAt | datetime2 | required |
| SubmittedAt | datetime2? | nullable |
| IsSubmitted | bit | required |
| SelectedSymptomIds | nvarchar(200)? | nullable |
| AssessmentAge | int? | nullable |
| AssessmentGender | nvarchar(20)? | nullable |
| DurationDays / Intensity / Frequency | int? | nullable |
| Conditions | nvarchar(200)? | nullable |
| WizardStep | nvarchar(40)? | nullable |
| FollowUpIndex | int | required |
| FollowUpQueueJson | nvarchar(max)? | nullable |
| RedFlagAcknowledged | bit | required |

Relationships: 1—* `UserResponses`, 1—* `SessionSymptoms`, 1—0..1 `SeverityResult`.

#### SessionSymptoms

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| SessionId | int | FK → UserSessions |
| SymptomId | int | FK → Symptoms |
| Source | int (`Selected`/`FollowUp`) | required |
| Prompt | nvarchar(500)? | nullable |

#### UserResponses

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| SessionId | int | FK |
| QuestionId | int | FK |
| SymptomId | int | required |
| Value | nvarchar(500) | required |
| AnsweredAt | datetime2 | required |

#### SeverityResults

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| SessionId | int | unique FK → UserSessions |
| SeverityLevel | int | required |
| SeverityConfidence | real? | nullable |
| SeverityExplanation | nvarchar(1000)? | nullable |
| ModelVersion | nvarchar(50)? | nullable |
| AiResponseSnapshotJson | nvarchar(max)? | nullable |
| CalculatedAt | datetime2 | required |

#### RecommendedTests

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| SeverityResultId | int | FK |
| MedicalTestId | int | FK |
| Explanation | nvarchar(2000) | required |
| Reason | nvarchar(1000)? | nullable |
| SeverityJustification | nvarchar(1000)? | nullable |
| Probability | real? | nullable |
| Priority | nvarchar(30)? | nullable |

#### AdminLogs

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| AdminUserId | int | required |
| Action / EntityType | nvarchar(max) | required |
| EntityId / Details | nvarchar(max)? | nullable |
| Timestamp | datetime2 | required |

#### SystemActivities

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| UserId | int? | nullable |
| ActionType | nvarchar(max) | required |
| SessionId | int? | nullable |
| Details | nvarchar(max)? | nullable |
| Timestamp | datetime2 | required |

#### DoctorPatients

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| DoctorUserId / PatientUserId | int | FK Users (restrict); unique pair index |
| AssignedAt | datetime2 | required |
| LastConsultSessionId | int? | FK UserSessions (set null) |

#### DoctorSessionReviews

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| SessionId | int | unique FK cascade |
| DoctorUserId | int | FK restrict |
| ClinicalNotes / HealthAdvice | nvarchar(4000) | required |
| ReviewedAt | datetime2 | required |

#### DoctorTestDecisions

| Column | Type | Key / null |
|--------|------|------------|
| Id | int identity | PK |
| DoctorSessionReviewId | int | FK cascade |
| MedicalTestId | int | FK restrict |
| RecommendedTestId | int? | FK NoAction |
| Decision | int (Confirmed/Rejected/Added) | required |
| Comment | nvarchar(1000)? | nullable |

### 3.2 Controllers (one-line purpose)

**Root**

| Controller | Purpose |
|------------|---------|
| `HomeController` | Marketing pages (index, services, how-it-works, about, privacy) |
| `AccountController` | Login / register / logout |
| `DashboardController` | Patient dashboard, history, profile edit |
| `SymptomController` | Guided symptom assessment wizard |
| `ResultsController` | Show ML results; download PDF |
| `ConsultController` | Patient requests / opens doctor consult linkage |
| `LabsController` | Nearby labs map UI + JSON API |

**Area Admin**

| Controller | Purpose |
|------------|---------|
| `DashboardController` | Admin analytics overview + admin profile |
| `MedicalTestsController` | List/edit medical test **descriptions** |
| `UserLogsController` | Browse admin + system activity logs |
| `SettingsController` | Settings page shell |

**Area Doctor**

| Controller | Purpose |
|------------|---------|
| `DashboardController` | Doctor home / assigned patients |
| `PatientsController` | Review recommendation, save decisions, patient history |

### 3.3 Services (one-line purpose)

| Service | Purpose |
|---------|---------|
| `AuthService` | BCrypt hash/verify; authenticate users |
| `ActivityLogService` | Write AdminLogs / SystemActivities |
| `AssessmentCatalog` | Load ML symptoms + follow-ups + red flags from CSV/JSON |
| `AssessmentFlow` | Wizard step helpers, follow-up queue JSON, severity advice text |
| `BodyMapCatalog` | Body regions/chips + gender-visible features |
| `MlInputMapper` | Map UI fields to FastAPI payload |
| `MlRecommendationService` | HTTP client to FastAPI `/predict` |
| `SymptomSubmissionService` | Persist severity/tests after submit |
| `PatientReportPdfGenerator` | QuestPDF patient report |
| `DoctorConsultService` | Assignments + save doctor reviews/decisions |
| `NearbyLabsService` | Geoapify Places or Overpass nearby facilities |

### 3.4 Symptom assessment flow (actual)

Wizard steps (`AssessmentSteps`): Welcome → Age → Gender → Conditions → Symptoms → FollowUp (max queue) → Days → Intensity → Frequency → Safety (red flags) → Review → Submit.

1. **Welcome** (`Symptom/Index`) → `Begin` creates/resumes `UserSession`.
2. **Age / Gender / Conditions** stored on session (+ mirrored to `User` where applicable).
3. **Symptoms UI** (`Views/Symptom/Symptoms.cshtml` + `BodyMapCatalog`):
   - Interactive body figure → region → sub-area chips → symptom chips (max 12 visible per region).
   - Common chips + full-text search; history features in collapsible group.
   - Gender filter via `BodyMapCatalog.IsVisibleForGender` (Male-only / Female-only feature sets).
4. **Follow-ups** sourced from:
   - `ai-model/data/mapping/follow_up_questions.csv`
   - appended `follow_up_questions_new.csv`
   - loaded by `AssessmentCatalog` (149 questions; gender column Any/Male/Female).
   - Answers Yes/No/Not sure; Yes adds feature as `SessionSymptom` with `Source=FollowUp`.
5. **Days / Intensity / Frequency** on `UserSessions`.
6. **Safety / red flags** — notice only; does not change prediction (`RedFlagAcknowledged`). RF1–RF12 from `red_flags.csv`:

| ID | Trigger features (all_of) |
|----|---------------------------|
| RF1 | chest_pain; breathlessness |
| RF2 | chest_pain; sweating |
| RF3 | weakness_of_one_body_side |
| RF4 | face_drooping |
| RF5 | slurred_speech |
| RF6 | stiff_neck; high_fever |
| RF7 | bleeding_gums; high_fever |
| RF8 | blood_in_sputum |
| RF9 | altered_sensorium |
| RF10 | chest_pain; pain_radiating_to_arm_or_jaw |
| RF11 | pelvic_pain; high_fever |
| RF12 | swollen_jaw; breathlessness |

7. **Advice levels** (`SeverityAdvice`): Mild = “Can usually be managed at home”; Moderate = “See a doctor”; Severe = “Seek emergency care”.
8. **Review** shows selected/follow-up symptoms + context; allows edit/back.
9. **Submit** → `SymptomSubmissionService` → `MlRecommendationService` → FastAPI → `SeverityResults` + `RecommendedTests`.

### 3.5 Where follow-up answers are stored

| Storage | What |
|---------|------|
| `UserSessions.FollowUpQueueJson` | Full follow-up queue including each answer |
| `SessionSymptoms` | Features added by Yes answers (`Source=FollowUp`, optional `Prompt`) |
| `UserResponses` | Legacy Q&A path (still used for history/PDF when present); guided flow does **not** require it |

### 3.6 Admin capabilities

- Dashboard analytics: total patients, total recommended-tests count, weekly screening counts, top recommended tests (Chart.js), recent activity feed (`Areas/Admin/Controllers/DashboardController`).
- Medical tests: **edit Description only** for existing rows (`Id==0` → BadRequest). **Cannot add new tests** via Admin UI.
- User logs (AdminLogs + SystemActivities).
- Settings page exists (shell).
- Profile edit for admin user.

### 3.7 Doctor review & nearby labs

**Doctor review**

- View assigned patient’s latest consult session recommendation.
- Confirm / reject AI tests; **add** extra tests; clinical notes + health advice → `DoctorSessionReviews` / `DoctorTestDecisions`.
- Patient history view.

**Nearby labs**

| Item | Fact |
|------|------|
| Primary API | Geoapify Places `https://api.geoapify.com/v2/places` (categories healthcare.hospital, healthcare.clinic_or_praxis) |
| Fallback | OpenStreetMap Overpass `https://overpass-api.de/api/interpreter` |
| Geoapify configured? | **No** — `appsettings.json` has `"GeoapifyApiKey": ""` |
| Live check (2026-12-01) | Overpass probe from this environment returned **HTTP 406 Not Acceptable**; Geoapify not usable without key. Runtime “still working” for end users **NOT FOUND** beyond empty-key config + code path. |

### 3.8 PDF contents (`PatientReportPdfGenerator`)

QuestPDF A4 report branded “PredictHealth”:

- Patient name/email, session id, date, severity + advice line.
- Symptoms referenced / reported (selected + follow-up prompts).
- Days / intensity / frequency line.
- Optional legacy “Your responses” Q&A table.
- Recommended tests with “Why this test?” explanation (+ Reason if present).
- Medical disclaimer footer + page numbers.

### 3.9 Integrations / CSS / Geoapify

| Question | Answer |
|----------|--------|
| OpenAI / Gemini / Groq / any LLM? | **No** (guided assessment docs/code: “No LLM”; no SDK/package references found) |
| Tailwind CSS? | **No** (Bootstrap 5.3.3 CDN + custom CSS) |
| Geoapify configured? | **No** (empty API key; Overpass fallback coded) |

### 3.10 Package versions

**NuGet (`HealthTestRecommendation.Web.csproj`)**

| Package | Version |
|---------|---------|
| BCrypt.Net-Next | 4.0.3 |
| Microsoft.EntityFrameworkCore | 8.0.11 |
| Microsoft.EntityFrameworkCore.SqlServer | 8.0.11 |
| Microsoft.EntityFrameworkCore.Design | 8.0.11 |
| Microsoft.EntityFrameworkCore.Tools | 8.0.11 |
| QuestPDF | 2024.10.3 |

**NuGet (`HealthTestRecommendation.Tests.csproj`)**

| Package | Version |
|---------|---------|
| coverlet.collector | 6.0.0 |
| Microsoft.AspNetCore.Mvc.Testing | 8.0.11 |
| Microsoft.EntityFrameworkCore.InMemory | 8.0.11 |
| Microsoft.NET.Test.Sdk | 17.8.0 |
| Moq | 4.21.0 |
| xunit | 2.5.3 |
| xunit.runner.visualstudio | 2.5.3 |

**Python (`ai-model/requirements.txt`)** — packages listed **without pinned versions**:

`pandas`, `numpy`, `scikit-learn`, `shap`, `joblib`, `matplotlib`, `seaborn`, `fastapi`, `uvicorn`, `pytest`, `jupyter`, `ipykernel`

Installed in local `ai-model/venv` (for reference; not pinned in requirements.txt):

| Package | Installed version |
|---------|-------------------|
| pandas | 3.0.6 |
| numpy | 2.4.6 |
| scikit-learn | 1.9.1 |
| shap | 0.51.0 |
| joblib | 1.6.0 |
| matplotlib | 3.11.2 |
| seaborn | 0.13.2 |
| fastapi | 0.143.1 |
| uvicorn | 0.54.0 |
| pytest | 9.1.1 |
| jupyter | 1.1.1 |
| ipykernel | 7.4.0 |

---

## 4. Tests

### 4.1 .NET automated tests

Command: `dotnet test HealthTestRecommendation.Tests` (2026-12-01).

| | |
|--|--|
| Total | **85** |
| Passed | **85** |
| Failed | **0** |
| Skipped | **0** |

| Test class | Cases | Covers |
|------------|------:|--------|
| `MlInputMapperTests` | 18 | Gender/frequency/conditions/duration/intensity mapping to ML payload |
| `AuthServiceTests` | 6 | BCrypt hash/verify; login success/failure paths via mocked repo |
| `AssessmentCatalogTests` | 9 | Loads 205 symptoms / 149 follow-ups / 12 red flags; gender queue; red-flag match RF1/RF10/RF11; skip invalid CSV rows |
| `RegisterViewModelValidationTests` | 36 | Register form validation (email, password, age, gender, etc.) |
| `LoginViewModelValidationTests` | 10 | Login form validation |
| `AccountControllerTests` | 6 | Login/register controller actions with invalid/valid model + redirects |

### 4.2 Python tests

| Item | Fact |
|------|------|
| `ai-model/tests/` | Contains only `.gitkeep` |
| pytest suites in repo | **NOT FOUND** (pytest is a dependency; Step 9 noted as future in `ai-model/docs/PLAN.md`) |

---

## 5. Quick reference — current model card

| Item | Value |
|------|-------|
| Bundle version | v4 |
| Clean rows | 703 (304 itachi + 399 curated) |
| Augmented rows | 5624 |
| Train/Test | 4496 / 1128 |
| Diseases / symptoms / tests | 88 / 205 / 76 |
| Features | 213 |
| Severity model | RandomForest (`t_severe=0.45`) |
| Tests model | RandomForest (`threshold=0.3`) |
| Acceptance / Holdout / New / Gap | 20/20 · 8/10 (H07,H08) · 20/24 · 39/10/3 |
