// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : UC4 AC9. Every /admin/vouchers address is for System Admins only.
//
//            A separate file from SecurityTests on purpose: that one belongs to
//            UC2 and R2 (523C0007), and adding UC4 rows to its AdminPages list
//            would mean two owners editing the same MemberData. The expensive
//            part, the WebApplicationFactory host, is shared rather than
//            duplicated by taking SecurityTests.App as the class fixture, so
//            this file costs one more database and no extra start-up.
// ---------------------------------------------------------------------------

using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using SaigonBite.Web.Controllers;

namespace SaigonBite.Tests;

/// <summary>UC4 FR19 is Admin-only: NFR4(b) asks for 403, not a redirect to the sign-in page.</summary>
public class VoucherSecurityTests : IClassFixture<SecurityTests.App>
{
    private readonly SecurityTests.App _app;
    public VoucherSecurityTests(SecurityTests.App app) => _app = app;

    /// <summary>
    /// Every route VouchersController declares. The ids do not have to exist: authorization runs
    /// before the action, so a forbidden request must never reach the point of looking one up -
    /// and if it did, a 404 instead of a 403 would itself be the leak this test looks for.
    /// </summary>
    public static TheoryData<string> VoucherPages => new()
    {
        "/admin/vouchers",
        "/admin/vouchers?show=deleted",
        "/admin/vouchers/create",
        "/admin/vouchers/1",
        "/admin/vouchers/1/edit",
        "/admin/vouchers/1/delete"
    };

    [Theory(DisplayName = "TC-VCH-SEC-01: Kitchen Staff, Shipper and Customer get HTTP 403 on every UC4 page (NFR4, AC9)")]
    [MemberData(nameof(VoucherPages))]
    public async Task Other_roles_get_403(string url)
    {
        foreach (var role in new[] { "KitchenStaff", "Shipper", "Customer" })
        {
            var response = await _app.Client(role).GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden,
                        $"{role} on {url}: {(int)response.StatusCode}");
        }
    }

    [Theory(DisplayName = "TC-VCH-SEC-02: an anonymous visitor is refused on every UC4 page (NFR4, AC9)")]
    [MemberData(nameof(VoucherPages))]
    public async Task Anonymous_is_refused(string url)
    {
        var response = await _app.Client(null).GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory(DisplayName = "TC-VCH-SEC-03: a System Admin can open the UC4 list, both its tabs and the create form (AC9)")]
    [InlineData("/admin/vouchers")]
    [InlineData("/admin/vouchers?show=deleted")]
    [InlineData("/admin/vouchers/create")]
    public async Task Admin_is_allowed(string url)
    {
        var response = await _app.Client("Admin").GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact(DisplayName = "TC-VCH-SEC-04: VouchersController is marked [Authorize(Roles = \"Admin\")] with no anonymous holes, and does not touch the database (NFR2, NFR4)")]
    public void The_controller_is_admin_only_and_does_not_touch_the_database()
    {
        var type = typeof(VouchersController);

        Assert.Equal("Admin", type.GetCustomAttribute<AuthorizeAttribute>()?.Roles);

        // A single [AllowAnonymous] on one action would undo the class-level attribute silently.
        Assert.DoesNotContain(
            type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly),
            m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null);

        // Strict layering: the controller may depend on IVoucherService, never on AppDbContext.
        // SecurityTests TC-SEC-06 already sweeps every controller, so this is the UC4-specific
        // statement of the same rule, kept here so a failure names the right owner.
        foreach (var ctor in type.GetConstructors())
            Assert.DoesNotContain(ctor.GetParameters(),
                p => p.ParameterType.Namespace?.StartsWith("SaigonBite.Data") == true);
    }

    [Fact(DisplayName = "TC-VCH-SEC-05: a POST to a UC4 route without an anti-forgery token is rejected (NFR4d, AC9)")]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var response = await _app.Client("Admin").PostAsync("/admin/vouchers/create",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Code"] = "HACK10",
                ["Input.Type"] = "Percent",
                ["Input.Value"] = "10",
                ["Input.MaxDiscount"] = "30000"
            }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
