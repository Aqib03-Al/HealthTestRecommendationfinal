using System.Net.Http.Json;
using System.Text.Json.Serialization;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Models.Admin;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class SettingsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _config;

    public SettingsController(
        AppDbContext db,
        IHttpClientFactory httpClientFactory,
        IConfiguration config)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _config = config;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "System Health";
        ViewData["AdminNav"] = "settings";
        return View(await BuildStatusAsync(ct));
    }

    private async Task<SystemSettingsViewModel> BuildStatusAsync(CancellationToken ct)
    {
        var vm = new SystemSettingsViewModel
        {
            CheckedAtLocal = DateTime.Now,
            ModelLabel = "Random Forest (severity and tests)"
        };

        await FillMlAsync(vm, ct);
        await FillDatabaseAsync(vm, ct);
        return vm;
    }

    private async Task FillMlAsync(SystemSettingsViewModel vm, CancellationToken ct)
    {
        var mlBase = (_config["MlApi:BaseUrl"] ?? "http://localhost:8000").TrimEnd('/');
        try
        {
            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            using var response = await client.GetAsync($"{mlBase}/health", ct);
            if (!response.IsSuccessStatusCode)
            {
                vm.MlOnline = false;
                return;
            }

            var body = await response.Content.ReadFromJsonAsync<MlHealthDto>(cancellationToken: ct);
            vm.MlOnline = true;
            vm.ModelVersion = string.IsNullOrWhiteSpace(body?.Version) ? null : body!.Version;
        }
        catch (Exception)
        {
            vm.MlOnline = false;
        }
    }

    private async Task FillDatabaseAsync(SystemSettingsViewModel vm, CancellationToken ct)
    {
        try
        {
            vm.DatabaseConnected = await _db.Database.CanConnectAsync(ct);
        }
        catch (Exception)
        {
            vm.DatabaseConnected = false;
        }
    }

    private sealed class MlHealthDto
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("version")]
        public string? Version { get; set; }

        [JsonPropertyName("severity_model")]
        public string? SeverityModel { get; set; }

        [JsonPropertyName("tests_model")]
        public string? TestsModel { get; set; }
    }
}
