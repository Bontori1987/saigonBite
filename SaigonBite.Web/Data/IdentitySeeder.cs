using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace SaigonBite.Web.Data;

public static class IdentitySeeder
{
    /// <summary>Program.cs, AFTER SeedData.EnsureSeededAsync: await IdentitySeeder.SeedAsync(app.Services);
    /// Creates the 4 roles and DEMO accounts (admin, kitchen staff of the first hub, shipper).
    /// DEMO ONLY: change or delete these passwords before deploying to a public host.</summary>
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var db = scope.ServiceProvider.GetRequiredService<SaigonBiteDbContext>();

        foreach (var r in Roles.All)
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        var firstHubId = await db.Hubs.OrderBy(h => h.Id).Select(h => (int?)h.Id).FirstOrDefaultAsync();

        await Ensure("admin@saigonbite.vn",   "System Admin",   "Admin@12345",   Roles.Admin,        null);
        await Ensure("kitchen@saigonbite.vn", "Kitchen Staff",  "Kitchen@12345", Roles.KitchenStaff, firstHubId);   // FR6: exactly one hub
        await Ensure("shipper@saigonbite.vn", "Demo Shipper",   "Shipper@12345", Roles.Shipper,      null);

        async Task Ensure(string email, string name, string password, string role, int? hubId)
        {
            if (await users.FindByEmailAsync(email) is not null) return;
            var u = new AppUser { UserName = email, Email = email, FullName = name, EmailConfirmed = true, HubId = hubId };
            if ((await users.CreateAsync(u, password)).Succeeded) await users.AddToRoleAsync(u, role);
        }
    }
}
