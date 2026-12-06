using System.Diagnostics;
using HealthTestRecommendation.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => View();
    public IActionResult Services() => View();
    public IActionResult HowItWorks() => View();
    public IActionResult About() => View();
    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
