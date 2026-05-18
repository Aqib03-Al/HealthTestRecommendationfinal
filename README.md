# Health Test Recommendation System

Restored ASP.NET Core 8.0 solution with:
- Patient registration/login/profile
- Symptom collection + follow-up flow
- File-based recommendation engine using JSON rules (temporary AI placeholder)
- Patient dashboard + results
- Admin dashboard + symptom/test management
- Doctor portal (single doctor): patient consult, review AI recommendations, approve/override tests
- SQL Server persistence (EF migrations)

## Open in Visual Studio
1. Open `HealthTestRecommendation.sln`
2. Set `HealthTestRecommendation.Web` as startup project
3. Run (F5)

Default admin:
- Email: `admin@healthtest.local`
- Password: `Admin@123`

Default patient:
- Email: `patient@healthtest.local`
- Password: `Patient@123`

Default doctor:
- Email: `doctor@healthtest.local`
- Password: `Doctor@123`

## Database

On first run after pulling doctor module changes, the app applies EF migrations automatically. If you have an old LocalDB database from `EnsureCreated`, delete the `HealthTestRecommendation` database once in SQL Server Object Explorer, then run the app again.

## Doctor module flow

1. Log in as patient, complete a symptom assessment.
2. Open **Doctor consult** in the sidebar (or **Contact doctor** on the dashboard).
3. Choose an assessment and click **Contact doctor** — you are assigned to Dr. Demo.
4. Track status on the **Doctor consult** page (pending → review complete).
5. Log in as doctor — review the patient and save the approved plan.
6. Patient sees the full plan on **Doctor consult** and on the results page.
