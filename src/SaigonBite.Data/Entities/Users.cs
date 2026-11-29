namespace SaigonBite.Data.Entities;

/// <summary>
/// One USERS table for every role, mapped table-per-hierarchy (BR18, section 2.4.3 note 1).
/// Owner of the account use case: UC5 (523K0043). Only the columns the skeleton needs are used here.
/// </summary>
public abstract class User
{
    public int Id { get; set; }
    public UserRole Role { get; set; }
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string PasswordHash { get; set; } = "";
    public bool IsVerified { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? DeactivatedAt { get; set; }
}

public abstract class Customer : User
{
    public CustomerType CustomerType { get; set; }
    public List<Address> Addresses { get; set; } = new();
}

/// <summary>Logs in with a 10-digit Vietnamese mobile number (BR18).</summary>
public class LocalCustomer : Customer
{
    public string PhoneNumber { get; set; } = "";
}

/// <summary>Logs in with email; passport 6-9 letters or digits (BR18).</summary>
public class ForeignTourist : Customer
{
    public string PassportNumber { get; set; } = "";
    public string Nationality { get; set; } = "";
}

/// <summary>Kitchen Staff (bound to exactly one hub), Shipper or System Admin (FR6).</summary>
public class StaffUser : User
{
    public int? HubId { get; set; }
    public Hub? Hub { get; set; }
}

public class Address
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string Label { get; set; } = "";
    public string StreetOrHotel { get; set; } = "";
    public string? RoomNumber { get; set; }
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public bool IsDeleted { get; set; }
}

public class VerificationCode
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public VerificationChannel Channel { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public byte Attempts { get; set; }
    public DateTime? UsedAt { get; set; }
}
