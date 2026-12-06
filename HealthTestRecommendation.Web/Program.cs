using HealthTestRecommendation.Application.Services;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Infrastructure.Repositories;
using HealthTestRecommendation.Web.Services;
using HealthTestRecommendation.Web.Services.NearbyLabs;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ISymptomRepository, SymptomRepository>();
builder.Services.AddScoped<IQuestionRepository, QuestionRepository>();
builder.Services.AddScoped<IMedicalTestRepository, MedicalTestRepository>();
builder.Services.AddScoped<IUserSessionRepository, UserSessionRepository>();
builder.Services.AddScoped<ISeverityResultRepository, SeverityResultRepository>();
builder.Services.AddScoped<IRecommendedTestRepository, RecommendedTestRepository>();

var mlBaseUrl = builder.Configuration["MlApi:BaseUrl"] ?? "http://localhost:8000";
if (!mlBaseUrl.EndsWith('/')) mlBaseUrl += "/";
var mlTimeout = builder.Configuration.GetValue("MlApi:TimeoutSeconds", 15);
builder.Services.AddHttpClient<IRecommendationService, MlRecommendationService>(client =>
{
    client.BaseAddress = new Uri(mlBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(mlTimeout);
});

builder.Services.AddSingleton(sp =>
{
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("AssessmentCatalog");
    return AssessmentCatalog.Load(message => logger.LogWarning("{Message}", message));
});
builder.Services.AddScoped<SymptomSubmissionService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ActivityLogService>();
builder.Services.AddScoped<PatientReportPdfGenerator>();

builder.Services.Configure<NearbyLabsOptions>(builder.Configuration.GetSection("NearbyLabs"));
builder.Services.Configure<DoctorModuleOptions>(builder.Configuration.GetSection(DoctorModuleOptions.SectionName));
builder.Services.AddScoped<DoctorConsultService>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("overpass", c =>
{
    // Per-request ~8s CTS in NearbyLabsService; keep client ceiling slightly higher.
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("PredictHealth-FYP/1.0 (ASP.NET Core; educational project)");
});
builder.Services.AddHttpClient("geoapify", c => { c.Timeout = TimeSpan.FromSeconds(10); });
builder.Services.AddScoped<INearbyLabsService, NearbyLabsService>();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

QuestPDF.Settings.License = LicenseType.Community;

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var catalog = scope.ServiceProvider.GetRequiredService<AssessmentCatalog>();
    app.Logger.LogInformation(
        "Assessment catalog: {Symptoms} symptoms, {FollowUps} follow-ups, {Flags} red flags, {Skipped} CSV rows skipped.",
        catalog.SymptomFeatures.Count,
        catalog.FollowUps.Count,
        catalog.RedFlags.Count,
        catalog.SkippedRowCount);
    await DatabaseInitializer.InitializeAsync(db);
    await DataSeeder.SeedAsync(db, scope.ServiceProvider, catalog);
}

app.Run();
