using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Account;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Controllers;

public class AccountController : Controller
{
    private readonly IUserRepository _users;
    private readonly AuthService _auth;
    public AccountController(IUserRepository users, AuthService auth) { _users = users; _auth = auth; }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null) { ViewData["ReturnUrl"] = returnUrl; return View(new LoginViewModel()); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null, CancellationToken ct = default)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(model);
        var user = await _auth.ValidateUserAsync(model.Email, model.Password);
        if (user == null) { ModelState.AddModelError(string.Empty, "Invalid email or password."); return View(model); }
        user.LastLoginAt = DateTime.UtcNow; await _users.UpdateAsync(user, ct);
        HttpContext.Session.SetCurrentUser(user);
        return LocalRedirect(returnUrl ?? Url.Action("Index", "Dashboard", new { area = user.Role == UserRole.Admin ? "Admin" : "" }) ?? "/");
    }

    [HttpGet]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return View(model);
        if (await _users.GetByEmailAsync(model.Email, ct) != null)
        {
            ModelState.AddModelError(nameof(RegisterViewModel.Email), "An account with this email already exists.");
            return View(model);
        }
        var user = new User
        {
            Name = model.Name, Email = model.Email, PasswordHash = _auth.HashPassword(model.Password),
            Age = model.Age, Gender = model.Gender, PreExistingConditions = model.PreExistingConditions, Role = UserRole.Patient
        };
        await _users.AddAsync(user, ct);
        HttpContext.Session.SetCurrentUser(user);
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        HttpContext.Session.ClearUser();
        return RedirectToAction("Index", "Home");
    }
}
