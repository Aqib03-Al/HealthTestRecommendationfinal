using HealthTestRecommendation.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => View();
    public IActionResult Services() => View();
    public IActionResult HowItWorks() => View();
    public IActionResult About() => View();
    public IActionResult Privacy() => View();
}
