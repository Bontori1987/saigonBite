using System.Globalization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Business;
using SaigonBite.Business.Seed;
using SaigonBite.Data;

var builder = WebApplication.CreateBuilder(args);

// Business + data layers (one call; controllers only see service interfaces).
builder.Services.AddSaigonBite(builder.Configuration);

builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
builder.Services.AddControllersWithViews(o =>
    {
        // NFR4(d): every state-changing form must carry an anti-forgery token.
        o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    })
    .AddViewLocalization()
    .AddDataAnnotationsLocalization(o => o.DataAnnotationLocalizerProvider = (_, f) => f.Create(typeof(SaigonBite.Web.SharedResource)));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/account/login";
        o.LogoutPath = "/account/logout";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        // NFR4(b): a signed-in user opening another role's page gets HTTP 403, not a redirect.
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

// EN / VI (NFR3). Both cultures format numbers the same way (1,322 and 10.7769), so map coordinates and
// VND amounts are read and shown identically in either language.
var en = new CultureInfo("en-US");
var vi = new CultureInfo("vi-VN") { NumberFormat = (NumberFormatInfo)en.NumberFormat.Clone() };
builder.Services.Configure<RequestLocalizationOptions>(o =>
{
    o.DefaultRequestCulture = new RequestCulture(en);
    o.SupportedCultures = o.SupportedUICultures = new[] { en, vi };
    o.RequestCultureProviders = new IRequestCultureProvider[] { new CookieRequestCultureProvider() };
});

var app = builder.Build();

// Create or upgrade the database from the EF Core migrations, then load demo data into an empty database.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    if (app.Configuration.GetValue<bool>("Seed:Enabled"))
    {
        var password = app.Configuration["Seed:DemoPassword"]
                       ?? throw new InvalidOperationException("Set Seed:DemoPassword in appsettings.Development.json.");
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync(password);
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/status/{0}");
app.UseHttpsRedirection();
app.UseRequestLocalization();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

public partial class Program;
