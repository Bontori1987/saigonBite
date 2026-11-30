using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace SaigonBite.Web.Controllers;

public class LanguageController : Controller
{
    /// <summary>EN/VI switch (NFR3b). The choice is stored in a cookie and read by the request-localization middleware.</summary>
    [HttpGet]
    public IActionResult Set(string culture, string? returnUrl)
    {
        if (culture is not ("en" or "vi")) culture = "en";
        Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
