using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Controllers;
using HealthTestRecommendation.Web.Models.Account;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HealthTestRecommendation.Tests.Controllers;

public class AccountControllerTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly AuthService _auth;
    private readonly AccountController _controller;

    public AccountControllerTests()
    {
        _auth = new AuthService(_users.Object);
        var activityLog = new ActivityLogService(CreateInMemoryDb());
        _controller = new AccountController(_users.Object, _auth, activityLog);
        SetupHttpContext(_controller);
    }

    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static void SetupHttpContext(Controller controller)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Session = new TestSession();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());

        var urlHelper = new Mock<IUrlHelper>();
        urlHelper.Setup(u => u.Action(It.IsAny<UrlActionContext>())).Returns("/Dashboard");
        controller.Url = urlHelper.Object;
    }

    [Fact]
    public async Task Login_with_invalid_model_returns_view_with_same_model()
    {
        var model = new LoginViewModel { Email = "bad", Password = "" };
        _controller.ModelState.AddModelError(nameof(model.Email), "Invalid email");

        var result = await _controller.Login(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(model, view.Model);
    }

    [Fact]
    public async Task Login_with_wrong_credentials_returns_view_and_error()
    {
        _users.Setup(r => r.GetByEmailAsync("patient@healthtest.local", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var model = new LoginViewModel
        {
            Email = "patient@healthtest.local",
            Password = "WrongPassword"
        };

        var result = await _controller.Login(model);

        Assert.IsType<ViewResult>(result);
        Assert.False(_controller.ModelState.IsValid);
        Assert.Contains(_controller.ModelState[string.Empty]!.Errors,
            e => e.ErrorMessage.Contains("Invalid email or password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Register_with_invalid_model_returns_view()
    {
        var model = new RegisterViewModel
        {
            Name = "",
            Email = "not-email",
            Password = "123",
            ConfirmPassword = "456",
            Age = 0
        };
        _controller.ModelState.AddModelError(nameof(model.Name), "Required");
        _controller.ModelState.AddModelError(nameof(model.Email), "Invalid");
        _controller.ModelState.AddModelError(nameof(model.Password), "Too short");
        _controller.ModelState.AddModelError(nameof(model.Age), "Out of range");

        var result = await _controller.Register(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(model, view.Model);
        _users.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Register_with_duplicate_email_returns_view_with_email_error()
    {
        _users.Setup(r => r.GetByEmailAsync("taken@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 9, Email = "taken@example.com" });

        var model = new RegisterViewModel
        {
            Name = "Ali Khan",
            Email = "taken@example.com",
            Password = "Secret1",
            ConfirmPassword = "Secret1",
            Age = 22
        };

        var result = await _controller.Register(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(model, view.Model);
        Assert.True(_controller.ModelState[nameof(RegisterViewModel.Email)]!.Errors.Count > 0);
        _users.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Register_with_valid_new_user_redirects_to_login_without_signing_in()
    {
        _users.Setup(r => r.GetByEmailAsync("new.user@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        _users.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User u, CancellationToken _) =>
            {
                u.Id = 42;
                return u;
            });

        var model = new RegisterViewModel
        {
            Name = "New User",
            Email = "new.user@example.com",
            Password = "Secret1",
            ConfirmPassword = "Secret1",
            Age = 30
        };

        var result = await _controller.Register(model);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.Login), redirect.ActionName);
        Assert.Null(redirect.ControllerName);
        Assert.Null(_controller.HttpContext.Session.GetInt32("UserId"));
        _users.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Email == "new.user@example.com" &&
            u.Name == "New User" &&
            u.Age == 30 &&
            u.Role == UserRole.Patient &&
            !string.IsNullOrEmpty(u.PasswordHash)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_with_valid_patient_credentials_redirects()
    {
        var hash = _auth.HashPassword("Patient@123");
        var user = new User
        {
            Id = 1,
            Name = "Demo Patient",
            Email = "patient@healthtest.local",
            PasswordHash = hash,
            Role = UserRole.Patient
        };
        _users.Setup(r => r.GetByEmailAsync("patient@healthtest.local", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _users.Setup(r => r.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var model = new LoginViewModel
        {
            Email = "patient@healthtest.local",
            Password = "Patient@123"
        };

        var result = await _controller.Login(model);

        Assert.IsType<LocalRedirectResult>(result);
        _users.Verify(r => r.UpdateAsync(It.Is<User>(u => u.Id == 1), It.IsAny<CancellationToken>()), Times.Once);
    }

    private sealed class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public string Id { get; } = Guid.NewGuid().ToString();
        public bool IsAvailable => true;
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }
}
