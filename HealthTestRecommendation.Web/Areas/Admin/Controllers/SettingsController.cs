using HealthTestRecommendation.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class SettingsController : Controller
{
    public IActionResult Index()
    {
        ViewData["Title"] = "Settings";
        ViewData["AdminNav"] = "settings";
        return View();
    }
}
