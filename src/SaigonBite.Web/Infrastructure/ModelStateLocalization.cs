using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;

namespace SaigonBite.Web.Infrastructure;

public static class ModelStateLocalization
{
    /// <summary>
    /// The data-annotation messages on the view models are resource keys ("Err.PhoneInvalid"). This turns them into the
    /// user's language (EN / VI) before the form is shown again.
    /// </summary>
    public static void LocalizeErrors(this ModelStateDictionary modelState, IStringLocalizer l)
    {
        foreach (var key in modelState.Keys.ToList())
        {
            var entry = modelState[key];
            if (entry is null || entry.Errors.Count == 0) continue;
            var messages = entry.Errors.Select(e => e.ErrorMessage).Where(m => !string.IsNullOrEmpty(m)).ToList();
            entry.Errors.Clear();
            foreach (var m in messages) entry.Errors.Add(l[m].Value);
        }
    }
}
