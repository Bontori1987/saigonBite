using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Accounts;
using SaigonBite.Business.Common;
using SaigonBite.Data.Entities;

namespace SaigonBite.Web
{
    /// <summary>Marker class for the shared EN / VI resource file (Resources/SharedResource.vi.resx). English text is the key.</summary>
    public sealed class SharedResource { }
}

namespace SaigonBite.Web.Infrastructure
{
    public static class Roles
    {
        public const string Admin = nameof(UserRole.Admin);
        public const string KitchenStaff = nameof(UserRole.KitchenStaff);
        public const string Shipper = nameof(UserRole.Shipper);
        public const string Customer = nameof(UserRole.Customer);
    }

    public static class ClaimsExtensions
    {
        public const string CustomerTypeClaim = "sb:customer_type";
        public const string HubIdClaim = "sb:hub_id";

        public static ClaimsPrincipal ToPrincipal(this SignedInUser u, string scheme)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, u.Id.ToString()),
                new(ClaimTypes.Name, u.FullName),
                new(ClaimTypes.Role, u.Role.ToString())
            };
            if (u.CustomerType is { } ct) claims.Add(new Claim(CustomerTypeClaim, ct.ToString()));
            if (u.HubId is { } hub) claims.Add(new Claim(HubIdClaim, hub.ToString()));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, scheme));
        }

        /// <summary>The presentation layer turns the cookie into an <see cref="Actor"/> for the services.</summary>
        public static Actor ToActor(this ClaimsPrincipal user) =>
            new(int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
                Enum.Parse<UserRole>(user.FindFirstValue(ClaimTypes.Role)!));
    }

    public static class ModelStateExtensions
    {
        /// <summary>Copies service errors into ModelState, translated into the user's language.</summary>
        public static void AddServiceErrors(this ModelStateDictionary modelState, ServiceResult result, IStringLocalizer l, string prefix = "")
        {
            foreach (var e in result.Errors)
            {
                var key = e.Field.Length == 0 ? "" : prefix + e.Field;
                modelState.AddModelError(key, l[e.Message, e.Args]);
            }
        }

        public static string Localize(this IStringLocalizer l, ServiceError e) => l[e.Message, e.Args];

        /// <summary>Readable English key for an order status ("OutForDelivery" -> "Out for delivery").</summary>
        public static string StatusLabel(string status) => status == nameof(OrderStatus.OutForDelivery) ? "Out for delivery" : status;
    }
}
