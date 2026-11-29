using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SaigonBite.Web.Controllers;

namespace SaigonBite.Tests;

/// <summary>
/// NFR4(b) and FR51: every UC2 and R2 address is for System Admins only. Runs the real MVC pipeline
/// (routing, filters, authorization) against a throw-away database; only the sign-in step is replaced.
/// </summary>
public class SecurityTests : IClassFixture<SecurityTests.App>
{
    private readonly App _app;
    public SecurityTests(App app) => _app = app;

    public static TheoryData<string> AdminPages => new()
    {
        "/admin/hubs", "/admin/hubs/create", "/admin/hubs/1", "/admin/hubs/1/edit", "/admin/hubs/1/deactivate",
        "/admin/reports/r2", "/admin/reports/r2.csv", "/admin/audit"
    };

    [Theory(DisplayName = "TC-SEC-01: Kitchen Staff, Shipper and Customer get HTTP 403 on every UC2 / R2 page (NFR4, FR51)")]
    [MemberData(nameof(AdminPages))]
    public async Task Other_roles_get_403(string url)
    {
        foreach (var role in new[] { "KitchenStaff", "Shipper", "Customer" })
        {
            var response = await _app.Client(role).GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{role} on {url}: {(int)response.StatusCode}");
        }
    }

    [Theory(DisplayName = "TC-SEC-02: an anonymous visitor is refused on every UC2 / R2 page (NFR4)")]
    [MemberData(nameof(AdminPages))]
    public async Task Anonymous_is_refused(string url)
    {
        var response = await _app.Client(null).GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory(DisplayName = "TC-SEC-03: a System Admin can open the UC2 list, the create form, R2 and its CSV")]
    [InlineData("/admin/hubs")]
    [InlineData("/admin/hubs/create")]
    [InlineData("/admin/reports/r2")]
    [InlineData("/admin/reports/r2.csv")]
    [InlineData("/admin/audit")]
    public async Task Admin_is_allowed(string url)
    {
        var response = await _app.Client("Admin").GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact(DisplayName = "TC-SEC-04: a POST without an anti-forgery token is rejected (NFR4d)")]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        var response = await _app.Client("Admin").PostAsync("/admin/settings/heavy-rain",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["on"] = "true" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact(DisplayName = "TC-SEC-05: every UC2 / R2 controller is marked [Authorize(Roles = \"Admin\")] (code check, NFR2/NFR4)")]
    public void Controllers_are_admin_only()
    {
        foreach (var type in new[] { typeof(HubsController), typeof(ReportsController), typeof(SettingsController), typeof(AuditController) })
        {
            var attr = type.GetCustomAttribute<AuthorizeAttribute>();
            Assert.True(attr?.Roles == "Admin", type.Name);
            Assert.DoesNotContain(type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly),
                m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null);
        }
    }

    [Fact(DisplayName = "TC-SEC-06: no UC2 / R2 controller depends on the database directly (strict layering, NFR2)")]
    public void Controllers_do_not_touch_the_database()
    {
        var controllers = typeof(HubsController).Assembly.GetTypes().Where(t => typeof(Controller).IsAssignableFrom(t));
        foreach (var c in controllers)
            foreach (var ctor in c.GetConstructors())
                Assert.DoesNotContain(ctor.GetParameters(), p => p.ParameterType.Namespace?.StartsWith("SaigonBite.Data") == true);
    }

    // ------------------------------------------------------------------ test host
    public sealed class App : WebApplicationFactory<Program>, IAsyncLifetime
    {
        private readonly string _db = "SaigonBite_Test_Web_" + Guid.NewGuid().ToString("N")[..8];
        private string ConnectionString => $@"Server=(localdb)\MSSQLLocalDB;Database={_db};Trusted_Connection=True;TrustServerCertificate=True";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:SaigonBite"] = ConnectionString,
                ["Seed:Enabled"] = "false"
            }));
            builder.ConfigureServices(s =>
            {
                s.AddAuthentication(TestAuth.Scheme).AddScheme<AuthenticationSchemeOptions, TestAuth>(TestAuth.Scheme, _ => { });
                s.PostConfigure<AuthenticationOptions>(o =>
                {
                    o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = o.DefaultForbidScheme = TestAuth.Scheme;
                });
            });
        }

        public HttpClient Client(string? role)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            if (role != null) client.DefaultRequestHeaders.Add(TestAuth.Header, role);
            return client;
        }

        public Task InitializeAsync() => Task.CompletedTask;

        async Task IAsyncLifetime.DisposeAsync()
        {
            using (var scope = Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<SaigonBite.Data.AppDbContext>().Database.EnsureDeletedAsync();
            await base.DisposeAsync();
        }
    }

    /// <summary>Signs the request in with the role named in a header (no header = anonymous).</summary>
    public sealed class TestAuth : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public new const string Scheme = "Test";
        public const string Header = "X-Test-Role";

        public TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : base(o, l, e) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(Header, out var role)) return Task.FromResult(AuthenticateResult.NoResult());
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Name, "Test " + role), new Claim(ClaimTypes.Role, role.ToString())
            }, Scheme);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme)));
        }
    }
}
