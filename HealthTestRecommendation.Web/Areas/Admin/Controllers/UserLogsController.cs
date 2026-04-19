using HealthTestRecommendation.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class UserLogsController : Controller
{
    public IActionResult Index()
    {
        ViewData["Title"] = "User Logs";
        ViewData["AdminNav"] = "userlogs";
        return View();
    }
}
