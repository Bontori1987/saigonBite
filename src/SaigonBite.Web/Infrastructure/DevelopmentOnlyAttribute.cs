// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Makes a controller exist only while the host runs in Development.
// ---------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SaigonBite.Web.Infrastructure;

/// <summary>
/// Answers 404 for every action on the controller unless the host environment is Development.
///
/// 404 and not 403: a 403 would confirm the route exists and is merely closed to this visitor, which
/// is information a demo shortcut should not hand out. From the outside the route is simply absent.
///
/// This is the only guard in the codebase that depends on the environment, so it is written once and
/// tested directly (DevSwitchTests). The rule is enforced in two independent places - the service
/// behind the controller is registered only in Development (Program.cs), and this filter - because a
/// password-free sign-in reaching production would be the single worst bug this project could ship,
/// and one forgotten condition should not be enough to cause it.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class DevelopmentOnlyAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
{
    /// <summary>
    /// Asks to run before every other filter. Kept low on purpose, but not relied upon: see
    /// <see cref="DevelopmentOnlyConvention"/> for why ordering alone was not enough.
    /// </summary>
    public int Order => int.MinValue;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var env = context.HttpContext.RequestServices.GetService<IWebHostEnvironment>();

        // A host with no IWebHostEnvironment at all is not one we can call Development, so it is
        // refused as well: the guard fails closed.
        if (env is null || !env.IsDevelopment())
            context.Result = new NotFoundResult();
    }
}

/// <summary>
/// Strips every action off a <see cref="DevelopmentOnlyAttribute"/> controller unless the host is in
/// Development, so the routes are never built in the first place and the 404 comes from routing.
///
/// This exists because the filter above was not sufficient, and the reason is worth recording. The
/// global AutoValidateAntiforgeryToken filter also runs in the authorization stage, and it won the
/// race despite Order = int.MinValue: a POST to /dev/switch on a non-Development host answered 400
/// "missing anti-forgery token", which confirms the route exists and would work with a token. Lower
/// Order did not fix it. A route that must look absent cannot be made absent by a filter that runs
/// inside the pipeline the route already entered - it has to not be registered. TC-DEV-01 is the
/// test that caught this and the one that keeps it caught.
///
/// The filter is kept as well. Two independent guards for a password-free sign-in is the right
/// number, and if someone adds the attribute to a controller without registering this convention,
/// the filter still refuses GET requests.
/// </summary>
public sealed class DevelopmentOnlyConvention : IControllerModelConvention
{
    private readonly bool _isDevelopment;

    public DevelopmentOnlyConvention(bool isDevelopment) => _isDevelopment = isDevelopment;

    public void Apply(ControllerModel controller)
    {
        if (_isDevelopment) return;
        if (!controller.Attributes.OfType<DevelopmentOnlyAttribute>().Any()) return;

        // No actions means no selectors, which means no entries in the route table.
        controller.Actions.Clear();
    }
}
