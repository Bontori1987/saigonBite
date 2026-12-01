// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : The demo role switcher must not exist outside Development.
//
//            This is the test that matters for DevController. The switcher signs
//            a browser in with no password at all, so the question is not
//            whether it works - that is visible by using it - but whether it is
//            reachable anywhere else. The test host runs as "Testing", which is
//            exactly the "some other environment" case, so asserting 404 here
//            proves the guard for every non-Development host.
// ---------------------------------------------------------------------------

using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Web.Controllers;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Tests;

public class DevSwitchTests : IClassFixture<SecurityTests.App>
{
    private readonly SecurityTests.App _app;
    public DevSwitchTests(SecurityTests.App app) => _app = app;

    [Theory(DisplayName = "TC-DEV-01: outside Development the switcher is indistinguishable from a route that never existed, for every role and anonymously")]
    [InlineData(null)]
    [InlineData("Admin")]
    [InlineData("Customer")]
    [InlineData("KitchenStaff")]
    [InlineData("Shipper")]
    public async Task The_switch_route_is_absent_outside_development(string? role)
    {
        FormUrlEncodedContent Body() => new(new Dictionary<string, string> { ["userId"] = "1" });

        var dev = await _app.Client(role).PostAsync("/dev/switch", Body());

        // The control request is the whole point. An earlier version of this test asserted a flat
        // 404 and failed, and the cause was not the guard: a POST to ANY path with no endpoint is
        // refused the same way, and what that status actually is depends on a separate defect in the
        // status-page pipeline (see docs/known-issues.md, POST-404). Comparing against a path no
        // controller has ever claimed states what this test really needs to state - the route is
        // absent - without depending on that defect being fixed or not.
        var control = await _app.Client(role).PostAsync(
            "/no-such-route-anywhere-" + Guid.NewGuid().ToString("N"), Body());

        Assert.Equal(control.StatusCode, dev.StatusCode);

        // And nothing succeeded: no redirect, no cookie, no sign-in. This is the stronger claim of
        // the two, and it is what a future guard answering from inside the pipeline would fail.
        Assert.True((int)dev.StatusCode >= 400, $"expected a refusal, got {(int)dev.StatusCode}");
        Assert.False(dev.Headers.Contains("Set-Cookie"), "a refused switch must not set a cookie");
    }

    [Fact(DisplayName = "TC-DEV-02: a GET on the switcher is 404 as well, so the route cannot be probed by hand")]
    public async Task A_get_is_also_absent()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Client("Admin").GetAsync("/dev/switch")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Client("Admin").GetAsync("/dev")).StatusCode);
    }

    [Fact(DisplayName = "TC-DEV-03: no page renders the switcher outside Development")]
    public async Task No_page_shows_the_switcher()
    {
        foreach (var url in new[] { "/", "/admin/hubs", "/admin/vouchers" })
        {
            var html = await (await _app.Client("Admin").GetAsync(url)).Content.ReadAsStringAsync();
            Assert.DoesNotContain("sb-devswitch", html);
            Assert.DoesNotContain("/dev/switch", html);
        }
    }

    [Fact(DisplayName = "TC-DEV-04: DevController carries [DevelopmentOnly] and is the only controller that does (code check)")]
    public void Only_the_dev_controller_is_development_only()
    {
        Assert.NotNull(typeof(DevController).GetCustomAttribute<DevelopmentOnlyAttribute>());

        // If the attribute ever lands on a real controller, that use case silently disappears from
        // every deployed build. Cheaper to catch here than in a demo.
        var others = typeof(DevController).Assembly.GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t) && t != typeof(DevController))
            .Where(t => t.GetCustomAttribute<DevelopmentOnlyAttribute>() != null)
            .Select(t => t.Name)
            .ToList();

        Assert.Empty(others);
    }

    [Fact(DisplayName = "TC-DEV-05: the switcher does not touch the database directly, like every other controller (NFR2)")]
    public void The_controller_respects_the_layering()
    {
        foreach (var ctor in typeof(DevController).GetConstructors())
            Assert.DoesNotContain(ctor.GetParameters(),
                p => p.ParameterType.Namespace?.StartsWith("SaigonBite.Data") == true);
    }
}
