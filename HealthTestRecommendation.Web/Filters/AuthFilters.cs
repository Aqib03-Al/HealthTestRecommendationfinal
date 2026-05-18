using HealthTestRecommendation.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HealthTestRecommendation.Web.Filters;

public class RequireLoginAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.HttpContext.Session.IsAuthenticated())
            context.Result = new RedirectToActionResult("Login", "Account", new { returnUrl = context.HttpContext.Request.Path });
    }
}

public class RequireAdminAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.HttpContext.Session.IsAuthenticated())
        {
            context.Result = new RedirectToActionResult("Login", "Account", new { returnUrl = context.HttpContext.Request.Path });
            return;
        }
        if (!context.HttpContext.Session.IsAdmin())
            context.Result = new RedirectToActionResult("Index", "Dashboard", null);
    }
}

public class RequireDoctorAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.HttpContext.Session.IsAuthenticated())
        {
            context.Result = new RedirectToActionResult("Login", "Account", new { returnUrl = context.HttpContext.Request.Path });
            return;
        }
        if (!context.HttpContext.Session.IsDoctor())
            context.Result = new RedirectToActionResult("Index", "Dashboard", null);
    }
}

public class RequirePatientAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.HttpContext.Session.IsAuthenticated())
        {
            context.Result = new RedirectToActionResult("Login", "Account", new { returnUrl = context.HttpContext.Request.Path });
            return;
        }
        if (!context.HttpContext.Session.IsPatient())
        {
            if (context.HttpContext.Session.IsAdmin())
                context.Result = new RedirectToActionResult("Index", "Dashboard", new { area = "Admin" });
            else if (context.HttpContext.Session.IsDoctor())
                context.Result = new RedirectToActionResult("Index", "Dashboard", new { area = "Doctor" });
            else
                context.Result = new RedirectToActionResult("Login", "Account", null);
        }
    }
}
