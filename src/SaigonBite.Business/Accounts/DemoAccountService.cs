// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Demo-only sign-in without a password, so one person running the
//            presentation can move between the four roles in one click instead
//            of signing out and back in for every step of BR10.
//
//            DELIBERATELY NOT PART OF ANY USE CASE. It implements no FR and no
//            BR, it is registered only when the host is in Development (see
//            Program.cs), and the controller in front of it answers 404 in every
//            other environment (DevelopmentOnlyAttribute, covered by
//            DevSwitchTests). Nothing in UC1 to UC7 may call it.
//
//            It is a separate file from AuthService.cs on purpose: that file is
//            UC5 and belongs to 523K0043, and a demo shortcut has no business
//            being inside the real sign-in path where it could be reached by
//            accident.
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Accounts;

/// <summary>One account offered by the demo switcher, already labelled for the menu.</summary>
public sealed record DemoAccount(int Id, string FullName, UserRole Role, string? Detail);

public interface IDemoAccountService
{
    /// <summary>The demo accounts, grouped in role order so the menu reads Admin, Kitchen, Shipper, Customer.</summary>
    Task<IReadOnlyList<DemoAccount>> ListAsync();

    /// <summary>
    /// The claims for a user, found by id and with no password checked. Returns null for an id that
    /// is not one of the accounts <see cref="ListAsync"/> offers, so a guessed id cannot be used to
    /// sign in as somebody outside the demo set.
    /// </summary>
    Task<SignedInUser?> AsAsync(int userId);
}

public sealed class DemoAccountService : IDemoAccountService
{
    /// <summary>
    /// The switcher is for staff and for the two seeded customers that the demo script uses. The 15
    /// generated guest accounts behind the historic orders are left out: they exist to give R1 and R2
    /// something to report on, and listing them would bury the four accounts that matter.
    /// </summary>
    /// <remarks>
    /// Identifiers, not emails. A Local Customer has no email at all - FR5 and BR18 make the phone
    /// number their identifier - so matching on Email alone would drop the demo's Local Customer
    /// from the menu and break the one flow the demo script is built around.
    /// </remarks>
    private static readonly string[] Offered =
    [
        "admin@saigonbite.test",
        "admin2@saigonbite.test",
        "kitchen.phoexpress@saigonbite.test",
        "shipper1@saigonbite.test",
        "shipper2@saigonbite.test",
        "shipper3@saigonbite.test",
        "shipper4@saigonbite.test",
        "0901234567",                      // Tran Van An, Local Customer: phone, per FR5
        "emma.tourist@saigonbite.test"
    ];

    private readonly AppDbContext _db;

    public DemoAccountService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<DemoAccount>> ListAsync()
    {
        var rows = await _db.Users.AsNoTracking()
            // Email or phone: see the remark on Offered. Written as two Contains rather than one
            // coalesced expression so EF translates it instead of falling back to the client.
            .Where(u => (u.Email != null && Offered.Contains(u.Email))
                     || Offered.Contains(((LocalCustomer)u).PhoneNumber))
            .Select(u => new
            {
                u.Id, u.FullName, u.Role, u.Email,
                // Projected rather than mapped afterwards so the useful half of the label - which
                // kitchen a staff member belongs to, which type a customer is - costs no extra query.
                HubName = (u as StaffUser)!.Hub!.Name,
                // Cast to the nullable form: Customer.CustomerType is not nullable, but a row that
                // is not a Customer has no value for it, and SQL returns NULL for the others.
                CustomerType = (CustomerType?)(u as Customer)!.CustomerType
            })
            .ToListAsync();

        return rows
            .OrderBy(r => RoleOrder(r.Role)).ThenBy(r => r.FullName)
            .Select(r => new DemoAccount(r.Id, r.FullName, r.Role, r.HubName ?? r.CustomerType?.ToString()))
            .ToList();
    }

    public async Task<SignedInUser?> AsAsync(int userId)
    {
        var u = await _db.Users.AsNoTracking()
            .Where(x => x.Id == userId
                     && ((x.Email != null && Offered.Contains(x.Email))
                      || Offered.Contains(((LocalCustomer)x).PhoneNumber)))
            .Select(x => new
            {
                x.Id, x.FullName, x.Role,
                CustomerType = (CustomerType?)(x as Customer)!.CustomerType,
                HubId = (x as StaffUser)!.HubId
            })
            .FirstOrDefaultAsync();

        // The same shape AuthService returns, so HttpContext.SignInAsync receives exactly the claim
        // set a real sign-in produces. A session that differed here - a missing HubId, say - would
        // behave subtly unlike the real thing and make the demo prove nothing.
        return u is null ? null : new SignedInUser(u.Id, u.FullName, u.Role, u.CustomerType, u.HubId);
    }

    private static int RoleOrder(UserRole role) => role switch
    {
        UserRole.Admin        => 0,
        UserRole.KitchenStaff => 1,
        UserRole.Shipper      => 2,
        UserRole.Customer     => 3,
        _                     => 4
    };
}
