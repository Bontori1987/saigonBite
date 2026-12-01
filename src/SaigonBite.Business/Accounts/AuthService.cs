using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Accounts;

public sealed record SignedInUser(int Id, string FullName, UserRole Role, CustomerType? CustomerType, int? HubId);

/// <summary>
/// Login skeleton shared by every use case. Identifier: phone number for Local Customers, email for everyone else
/// (BR18, A-10). Passwords are verified with the ASP.NET Core Identity PBKDF2 hasher (NFR4).
/// Registration, OTP and account management belong to UC5 (owner 523K0043).
/// </summary>
public interface IAuthService
{
    /// <summary>Returns null for a wrong identifier, a wrong password or an inactive account: one generic failure.</summary>
    Task<SignedInUser?> SignInAsync(string identifier, string password);
}

public sealed class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher;

    public AuthService(AppDbContext db, IPasswordHasher<User> hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    public async Task<SignedInUser?> SignInAsync(string identifier, string password)
    {
        var id = (identifier ?? "").Trim();
        if (id.Length == 0 || string.IsNullOrEmpty(password)) return null;

        User? user = id.Contains('@')
            ? await _db.Users.FirstOrDefaultAsync(u => u.Email == id)
            : await _db.Users.OfType<LocalCustomer>().FirstOrDefaultAsync(u => u.PhoneNumber == id);
        if (user is null || !user.IsActive || !user.IsVerified) return null;   // UC5: the code must be confirmed first (FR3)

        var check = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (check == PasswordVerificationResult.Failed) return null;

        return new SignedInUser(user.Id, user.FullName, user.Role, (user as Customer)?.CustomerType, (user as StaffUser)?.HubId);
    }
}
