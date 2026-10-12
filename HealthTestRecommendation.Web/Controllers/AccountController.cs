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
    private readonly ActivityLogService _activityLog;
    public AccountController(IUserRepository users, AuthService auth, ActivityLogService activityLog) { _users = users; _auth = auth; _activityLog = activityLog; }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        // Always start with empty fields — do not prepopulate email/password.
        ModelState.Clear();
        return View(new LoginViewModel { Email = string.Empty, Password = string.Empty });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null, CancellationToken ct = default)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(model);
        var user = await _auth.ValidateUserAsync(model.Email, model.Password);
        if (user == null) { ModelState.AddModelError(string.Empty, "Invalid email or password."); return View(model); }
        user.LastLoginAt = DateTime.UtcNow; await _users.UpdateAsync(user, ct);
        HttpContext.Session.SetCurrentUser(user);
        await _activityLog.LogUserAsync(user.Id, "Login", details: $"Role={user.Role}", ct: ct);
        if (user.Role == UserRole.Admin)
            await _activityLog.LogAdminAsync(user.Id, "Login", "Auth", user.Id.ToString(), "Admin logged in", ct);

        var redirect = user.Role switch
        {
            UserRole.Admin => Url.Action("Index", "Dashboard", new { area = "Admin" }),
            UserRole.Doctor => Url.Action("Index", "Dashboard", new { area = "Doctor" }),
            _ => Url.Action("Index", "Dashboard")
        };
        return LocalRedirect(returnUrl ?? redirect ?? "/");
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
        await _activityLog.LogUserAsync(user.Id, "Register", details: "New patient account created", ct: ct);
        TempData["Success"] = "Account created successfully. Please sign in.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct = default)
    {
        var userId = HttpContext.Session.GetCurrentUserId();
        var isAdmin = HttpContext.Session.IsAdmin();
        if (userId.HasValue)
        {
            await _activityLog.LogUserAsync(userId.Value, "Logout", ct: ct);
            if (isAdmin)
                await _activityLog.LogAdminAsync(userId.Value, "Logout", "Auth", userId.Value.ToString(), "Admin logged out", ct);
        }
        HttpContext.Session.Clear();
        HttpContext.Session.ClearUser();
        return RedirectToAction("Index", "Home");
    }
}
