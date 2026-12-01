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

// UC1: the cart lives in the browser session until the order is placed. It is a presentation
// concern only - nothing in the business layer knows a cart exists (see Infrastructure/OrderCart.cs).
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromHours(2);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;   // the cart cannot work without it, so no consent gate
});

// Demo role switcher (DevController, _DevSwitch.cshtml). Registered only here, so outside
// Development the controller cannot even be constructed - the [DevelopmentOnly] filter on it is the
// second, independent guard. It signs a browser in with no password and must never leave a dev box.
if (builder.Environment.IsDevelopment())
    builder.Services.AddScoped<SaigonBite.Business.Accounts.IDemoAccountService,
                               SaigonBite.Business.Accounts.DemoAccountService>();

builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
builder.Services.AddControllersWithViews(o =>
    {
        // NFR4(d): every state-changing form must carry an anti-forgery token.
        o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());

        // Outside Development, a [DevelopmentOnly] controller gets no routes at all. Without this
        // the demo switcher's POST answered 400 instead of 404 and so advertised its own existence.
        o.Conventions.Add(new SaigonBite.Web.Infrastructure.DevelopmentOnlyConvention(
            builder.Environment.IsDevelopment()));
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
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

public partial class Program;
