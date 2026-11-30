using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SaigonBite.Web.ViewModels;

public static class Rx
{
    public const string Phone = @"^0[35789]\d{8}$";          // FR4: 10 digits starting 03/05/07/08/09
    public const string Passport = @"^[A-Za-z0-9]{6,9}$";    // FR4: 6 to 9 letters or digits
}

public class LoginVm
{
    [Required(ErrorMessage = "Err.IdentifierRequired")] public string Identifier { get; set; } = "";   // phone (Local) or email
    [Required(ErrorMessage = "Err.PasswordRequired"), DataType(DataType.Password)] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public class RegisterLocalVm
{
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "Err.PhoneInvalid"), RegularExpression(Rx.Phone, ErrorMessage = "Err.PhoneInvalid")] public string Phone { get; set; } = "";
    [Required(ErrorMessage = "Err.PasswordWeak"), MinLength(8, ErrorMessage = "Err.PasswordWeak"), DataType(DataType.Password)] public string Password { get; set; } = "";
}

public class RegisterTouristVm
{
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "Err.PassportInvalid"), RegularExpression(Rx.Passport, ErrorMessage = "Err.PassportInvalid")] public string PassportNumber { get; set; } = "";
    [Required(ErrorMessage = "Err.NationalityRequired")] public string Nationality { get; set; } = "";
    [Required(ErrorMessage = "Err.EmailInvalid"), EmailAddress(ErrorMessage = "Err.EmailInvalid")] public string Email { get; set; } = "";
    [Required(ErrorMessage = "Err.PasswordWeak"), MinLength(8, ErrorMessage = "Err.PasswordWeak"), DataType(DataType.Password)] public string Password { get; set; } = "";
}

public class RegisterPageVm
{
    public bool IsTourist { get; set; }
    public RegisterLocalVm Local { get; set; } = new();
    public RegisterTouristVm Tourist { get; set; } = new();
}

public class VerifyVm
{
    public string UserId { get; set; } = "";
    [Required(ErrorMessage = "Err.CodRequired")] public string Code { get; set; } = "";
    public string? DemoCode { get; set; }          // shown on screen because SMS / email are simulated (FR3, A-03)
}

public class UserListVm
{
    public List<UserRow> Users { get; set; } = new();
    public string? Q { get; set; }
}
public record UserRow(string Id, string Name, string Role, string Identifier, string? HubName, bool IsActive);

public class CreateStaffVm
{
    [Required(ErrorMessage = "Err.NameRequired")] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "Err.EmailInvalid"), EmailAddress(ErrorMessage = "Err.EmailInvalid")] public string Email { get; set; } = "";
    [Required] public string Role { get; set; } = "KitchenStaff";
    public int? HubId { get; set; }
    [Required(ErrorMessage = "Err.PasswordWeak"), MinLength(8, ErrorMessage = "Err.PasswordWeak")] public string Password { get; set; } = "";
    public List<SelectListItem> Hubs { get; set; } = new();
}
