// ---------------------------------------------------------------------------
// UC5 User Accounts (owner 523K0043, M3): registration, the simulated verification code, and account
// management by the Admin. FR1-FR7, BR18. Ported from M3's branch onto the shared USERS table
// (one table for every role, section 2.4.3), so orders, hubs and history keep pointing at the same ids.
// ---------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Accounts;

public sealed record IssuedCode(int UserId, string Code);

public sealed record UserRow(int Id, string Name, UserRole Role, string Identifier, string? HubName, bool IsActive);

public interface IRegistrationService
{
    /// <summary>FR1, BR18: a Local Customer signs up with a 10-digit mobile number (03, 05, 07, 08 or 09).</summary>
    Task<ServiceResult<IssuedCode>> RegisterLocalAsync(string fullName, string phone, string password);

    /// <summary>FR2, BR18: a Foreign Tourist signs up with passport number, nationality and email.</summary>
    Task<ServiceResult<IssuedCode>> RegisterTouristAsync(string fullName, string passport, string nationality, string email, string password);

    /// <summary>FR3: 6 digits, valid 5 minutes, 5 attempts. SMS and email are simulated, so the code is shown on screen (A-03).</summary>
    Task<ServiceResult<SignedInUser>> VerifyAsync(int userId, string code);

    /// <summary>A new code for an account that has not verified yet (the old one expired or ran out of attempts).</summary>
    Task<IssuedCode?> ReissueAsync(int userId);

    /// <summary>Issues a fresh code for an account that registered but has not verified yet; null when the password does not match.</summary>
    Task<IssuedCode?> ResendIfPendingAsync(string identifier, string password);

    Task<PagedList<UserRow>> ListAsync(string? search, int page, int pageSize);
    Task<ServiceResult> CreateStaffAsync(string fullName, string email, UserRole role, int? hubId, string password, Actor actor);
    Task<ServiceResult> SetActiveAsync(int userId, bool active, Actor actor);
    Task<IReadOnlyList<(int Id, string Name)>> HubOptionsAsync();
}

public sealed class RegistrationService : IRegistrationService
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

    private static readonly Regex Phone = new(@"^0[35789]\d{8}$", RegexOptions.Compiled);
    private static readonly Regex Passport = new(@"^[A-Za-z0-9]{6,9}$", RegexOptions.Compiled);

    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public RegistrationService(AppDbContext db, IPasswordHasher<User> hasher, IAuditService audit, IClock clock)
    {
        _db = db;
        _hasher = hasher;
        _audit = audit;
        _clock = clock;
    }

    // ------------------------------------------------------------------ registration
    public async Task<ServiceResult<IssuedCode>> RegisterLocalAsync(string fullName, string phone, string password)
    {
        var r = new ServiceResult();
        var name = Clean(fullName);
        phone = (phone ?? "").Trim();
        if (name.Length == 0) r.AddError("FullName", "Err.NameRequired");
        if (!Phone.IsMatch(phone)) r.AddError("Phone", "Err.PhoneInvalid");
        if (string.IsNullOrEmpty(password) || password.Length < 8) r.AddError("Password", "Err.PasswordWeak");
        if (!r.Succeeded) return ServiceResult<IssuedCode>.From(r);

        // FR4: the number stays taken even after the old account is deactivated.
        if (await _db.Users.OfType<LocalCustomer>().AnyAsync(u => u.PhoneNumber == phone))
            return ServiceResult<IssuedCode>.From(ServiceResult.Fail("", "Err.Duplicate"));

        var user = new LocalCustomer { FullName = name, PhoneNumber = phone, Role = UserRole.Customer, CustomerType = CustomerType.Local };
        return await CreateCustomerAsync(user, password, VerificationChannel.Sms);
    }

    public async Task<ServiceResult<IssuedCode>> RegisterTouristAsync(string fullName, string passport, string nationality, string email, string password)
    {
        var r = new ServiceResult();
        var name = Clean(fullName);
        passport = (passport ?? "").Trim().ToUpperInvariant();
        email = (email ?? "").Trim();
        nationality = Clean(nationality);
        if (name.Length == 0) r.AddError("FullName", "Err.NameRequired");
        if (!Passport.IsMatch(passport)) r.AddError("PassportNumber", "Err.PassportInvalid");
        if (nationality.Length == 0) r.AddError("Nationality", "Err.NationalityRequired");
        if (!IsEmail(email)) r.AddError("Email", "Err.EmailInvalid");
        if (string.IsNullOrEmpty(password) || password.Length < 8) r.AddError("Password", "Err.PasswordWeak");
        if (!r.Succeeded) return ServiceResult<IssuedCode>.From(r);

        if (await _db.Users.AnyAsync(u => u.Email == email)
            || await _db.Users.OfType<ForeignTourist>().AnyAsync(u => u.PassportNumber == passport && u.Nationality == nationality))
            return ServiceResult<IssuedCode>.From(ServiceResult.Fail("", "Err.Duplicate"));

        var user = new ForeignTourist { FullName = name, Email = email, PassportNumber = passport, Nationality = nationality, Role = UserRole.Customer, CustomerType = CustomerType.Tourist };
        return await CreateCustomerAsync(user, password, VerificationChannel.Email);
    }

    private async Task<ServiceResult<IssuedCode>> CreateCustomerAsync(Customer user, string password, VerificationChannel channel)
    {
        user.PasswordHash = _hasher.HashPassword(user, password);
        user.IsVerified = false;
        user.IsActive = true;
        user.CreatedAt = _clock.Now;
        // Demo simplification: UC1 needs a delivery address to start an order and there is no address screen yet,
        // so every new customer gets one default address in the centre of District 1 to edit later.
        user.Addresses.Add(new Address { Label = "Home", StreetOrHotel = "Default address (District 1)", Latitude = 10.7769m, Longitude = 106.7009m });
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return ServiceResult<IssuedCode>.Ok(await IssueCodeAsync(user.Id, channel));
    }

    // ------------------------------------------------------------------ verification code (FR3)
    private async Task<IssuedCode> IssueCodeAsync(int userId, VerificationChannel channel)
    {
        var now = _clock.Now;
        foreach (var old in await _db.VerificationCodes.Where(c => c.UserId == userId && c.UsedAt == null).ToListAsync())
            old.UsedAt = now;                                              // only the newest code can be used
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        _db.VerificationCodes.Add(new VerificationCode { UserId = userId, Channel = channel, CodeHash = Hash(userId, code), ExpiresAt = now + CodeLifetime });
        await _db.SaveChangesAsync();
        return new IssuedCode(userId, code);
    }

    public async Task<ServiceResult<SignedInUser>> VerifyAsync(int userId, string code)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return ServiceResult<SignedInUser>.From(ServiceResult.Fail("", "Err.NotFound"));
        if (user.IsVerified) return ServiceResult<SignedInUser>.Ok(ToSignedIn(user));

        code = (code ?? "").Trim();
        if (code.Length == 0) return ServiceResult<SignedInUser>.From(ServiceResult.Fail("Code", "Err.CodRequired"));

        var now = _clock.Now;
        var pending = await _db.VerificationCodes.Where(c => c.UserId == userId && c.UsedAt == null).OrderByDescending(c => c.Id).FirstOrDefaultAsync();
        if (pending is null || pending.ExpiresAt < now || pending.Attempts >= MaxAttempts)
            return ServiceResult<SignedInUser>.From(ServiceResult.Fail("", "Err.CodeExpired"));   // the caller issues a fresh code

        pending.Attempts++;
        if (pending.CodeHash != Hash(userId, code))
        {
            await _db.SaveChangesAsync();
            return ServiceResult<SignedInUser>.From(ServiceResult.Fail("", "Err.CodeWrong"));
        }

        pending.UsedAt = now;
        user.IsVerified = true;
        await _db.SaveChangesAsync();
        return ServiceResult<SignedInUser>.Ok(ToSignedIn(user));
    }

    public async Task<IssuedCode?> ReissueAsync(int userId)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.IsVerified) return null;
        return await IssueCodeAsync(userId, user is ForeignTourist ? VerificationChannel.Email : VerificationChannel.Sms);
    }

    public async Task<IssuedCode?> ResendIfPendingAsync(string identifier, string password)
    {
        var id = (identifier ?? "").Trim();
        User? user = id.Contains('@')
            ? await _db.Users.FirstOrDefaultAsync(u => u.Email == id)
            : await _db.Users.OfType<LocalCustomer>().FirstOrDefaultAsync(u => u.PhoneNumber == id);
        if (user is null || !user.IsActive || user.IsVerified) return null;
        if (_hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed) return null;
        return await IssueCodeAsync(user.Id, user is ForeignTourist ? VerificationChannel.Email : VerificationChannel.Sms);
    }

    private static SignedInUser ToSignedIn(User u) => new(u.Id, u.FullName, u.Role, (u as Customer)?.CustomerType, (u as StaffUser)?.HubId);

    // The code is stored hashed, never in clear text (NFR4).
    private static string Hash(int userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{code}")));

    // ------------------------------------------------------------------ account management by the Admin (FR6)
    /// <summary>
    /// FR6: the account list, one page at a time.
    ///
    /// The page is cut in memory here, not in SQL, and that is deliberate rather than an oversight.
    /// Identifier is a computed column - a Local Customer's phone or anyone else's email - so the
    /// search has to run after the rows are materialised, and a SQL LIKE would match by the
    /// database collation instead of OrdinalIgnoreCase, quietly changing which accounts are found.
    /// The read is already bounded by the Take(300) below, so it cannot grow without limit. If the
    /// table ever outgrows that, the fix is to store the identifier as a real column and move both
    /// the search and the page into SQL, the way SearchAsync in MenuService does.
    /// </summary>
    public async Task<PagedList<UserRow>> ListAsync(string? search, int page, int pageSize)
    {
        var rows = await _db.Users.AsNoTracking()
            .OrderBy(u => u.Role).ThenBy(u => u.FullName)
            .Select(u => new
            {
                u.Id, u.FullName, u.Role, u.Email, u.IsActive,
                Phone = u is LocalCustomer ? ((LocalCustomer)u).PhoneNumber : null,
                HubName = u is StaffUser && ((StaffUser)u).Hub != null ? ((StaffUser)u).Hub!.Name : null
            }).ToListAsync();
        var list = rows.Select(u => new UserRow(u.Id, u.FullName, u.Role, u.Phone ?? u.Email ?? "", u.HubName, u.IsActive));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(u => u.Name.Contains(s, StringComparison.OrdinalIgnoreCase) || u.Identifier.Contains(s, StringComparison.OrdinalIgnoreCase));
        }

        var matched = list.Take(300).ToList();

        pageSize = PageInfo.CleanSize(pageSize);
        page = PageInfo.CleanPage(page);
        var info = new PageInfo(page, pageSize, matched.Count);
        if (page > info.TotalPages) info = info with { Page = info.TotalPages };

        return new PagedList<UserRow>(
            matched.Skip((info.Page - 1) * info.PageSize).Take(info.PageSize).ToList(), info);
    }

    public async Task<IReadOnlyList<(int Id, string Name)>> HubOptionsAsync() =>
        (await _db.Hubs.AsNoTracking().OrderBy(h => h.Name).Select(h => new { h.Id, h.Name }).ToListAsync()).Select(h => (h.Id, h.Name)).ToList();

    public async Task<ServiceResult> CreateStaffAsync(string fullName, string email, UserRole role, int? hubId, string password, Actor actor)
    {
        var r = new ServiceResult();
        var name = Clean(fullName);
        email = (email ?? "").Trim();
        if (name.Length == 0) r.AddError("FullName", "Err.NameRequired");
        if (!IsEmail(email)) r.AddError("Email", "Err.EmailInvalid");
        if (role == UserRole.Customer) r.AddError("Role", "Err.RoleInvalid");
        if (string.IsNullOrEmpty(password) || password.Length < 8) r.AddError("Password", "Err.PasswordWeak");
        // FR6: a Kitchen Staff account belongs to exactly one hub; every other staff role to none (CHECK constraint).
        if (role == UserRole.KitchenStaff && (hubId is null || !await _db.Hubs.AnyAsync(h => h.Id == hubId))) r.AddError("HubId", "Err.HubRequired");
        if (role != UserRole.KitchenStaff) hubId = null;
        if (!r.Succeeded) return r;
        if (await _db.Users.AnyAsync(u => u.Email == email)) return ServiceResult.Fail("Email", "Err.Duplicate");

        var user = new StaffUser { FullName = name, Email = email, Role = role, HubId = hubId, IsVerified = true, IsActive = true, CreatedAt = _clock.Now };
        user.PasswordHash = _hasher.HashPassword(user, password);
        _db.Users.Add(user);
        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SaveChangesAsync();
        _audit.Record(actor, "User", user.Id.ToString(), "Create", null, new { user.FullName, user.Email, Role = role.ToString(), user.HubId });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SetActiveAsync(int userId, bool active, Actor actor)
    {
        if (userId == actor.Id) return ServiceResult.Fail("", "Err.Forbidden");             // an Admin cannot lock themselves out
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return ServiceResult.Fail("", "Err.NotFound");
        var was = user.IsActive;
        user.IsActive = active;
        user.DeactivatedAt = active ? null : _clock.Now;                                    // soft delete: history stays (FR6)
        _audit.Record(actor, "User", userId.ToString(), active ? "Reactivate" : "Deactivate", new { IsActive = was }, new { IsActive = active });
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    private static string Clean(string? s) => string.Join(' ', (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool IsEmail(string s) => s.Length is > 3 and <= 256 && Regex.IsMatch(s, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");
}
