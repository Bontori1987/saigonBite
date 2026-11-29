using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Options;
using SaigonBite.Business.Settings;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

public sealed record HubListViewModel(HubListPage Page, string? Search, HubListFilter Filter, RainFlagState Rain);

public sealed class HubFormViewModel
{
    public int? Id { get; set; }
    public HubInput Input { get; set; } = new();
    public IReadOnlyList<BrandOption> Brands { get; set; } = Array.Empty<BrandOption>();
    public IReadOnlyList<string> Districts { get; set; } = HoChiMinhCity.Districts;
    public HubLoad? CurrentLoad { get; set; }
    public PricingPolicy Policy { get; set; } = new();
    public bool ConcurrencyConflict { get; set; }
}

public sealed record HubDetailViewModel(HubDetail Hub, IReadOnlyList<AuditEntry> History);

/// <summary>
/// UC2 Manage Hubs &amp; Capacity (523C0007). Presentation only: it checks the role and the form, calls
/// <see cref="IHubService"/> and picks a view. No business rule and no database access here (NFR2).
/// </summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/hubs")]
public sealed class HubsController : Controller
{
    private readonly IHubService _hubs;
    private readonly ISystemSettingService _settings;
    private readonly IAuditService _audit;
    private readonly IStringLocalizer<SharedResource> _l;
    private readonly PricingPolicy _policy;

    public HubsController(IHubService hubs, ISystemSettingService settings, IAuditService audit,
                          IStringLocalizer<SharedResource> l, IOptions<PricingPolicy> policy)
    {
        _hubs = hubs;
        _settings = settings;
        _audit = audit;
        _l = l;
        _policy = policy.Value;
    }

    // ---------------- Read (FR9)
    [HttpGet("")]
    public async Task<IActionResult> Index(string? search, string? show)
    {
        var filter = show == "deactivated" ? HubListFilter.Deactivated : HubListFilter.Active;
        var page = await _hubs.ListAsync(search, filter);
        return View(new HubListViewModel(page, search, filter, await _settings.GetHeavyRainAsync()));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var hub = await _hubs.GetDetailAsync(id);
        if (hub is null) return NotFound();
        return View(new HubDetailViewModel(hub, await _audit.ListAsync("Hub", id.ToString(), 20)));
    }

    // ---------------- Create (FR8)
    [HttpGet("create")]
    public async Task<IActionResult> Create() => View("Form", await FormAsync(null, new HubInput()));

    [HttpPost("create")]
    public async Task<IActionResult> Create([Bind(Prefix = "Input")] HubInput input)
    {
        if (!ModelState.IsValid) return View("Form", await FormAsync(null, input));

        var result = await _hubs.CreateAsync(input, User.ToActor());
        if (!result.Succeeded)
        {
            ModelState.AddServiceErrors(result, _l, "Input.");
            return View("Form", await FormAsync(null, input));
        }
        TempData["Flash"] = _l["Hub “{0}” was created. Its load starts at 0% (Quiet).", input.Name!.Trim()].Value;
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Update (FR10)
    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var input = await _hubs.GetInputAsync(id);
        return input is null ? NotFound() : View("Form", await FormAsync(id, input));
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Input")] HubInput input)
    {
        if (!ModelState.IsValid) return View("Form", await FormAsync(id, input));

        var result = await _hubs.UpdateAsync(id, input, User.ToActor());
        if (!result.Succeeded)
        {
            ModelState.AddServiceErrors(result, _l, "Input.");
            var vm = await FormAsync(id, input);
            vm.ConcurrencyConflict = result.IsConcurrencyConflict;
            return View("Form", vm);
        }
        TempData["Flash"] = _l["Hub “{0}” was saved. The load uses the new capacity from now on; placed orders keep their price.", input.Name!.Trim()].Value;
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------- Delete = deactivate (FR11)
    [HttpGet("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id)
    {
        var hub = await _hubs.GetDetailAsync(id);
        if (hub is null) return NotFound();
        return View(hub);
    }

    [HttpPost("{id:int}/deactivate"), ActionName("Deactivate")]
    public async Task<IActionResult> DeactivateConfirmed(int id)
    {
        var result = await _hubs.DeactivateAsync(id, User.ToActor());
        if (!result.Succeeded)
        {
            TempData["Error"] = _l.Localize(result.Errors[0]);
            return RedirectToAction(nameof(Deactivate), new { id });
        }
        TempData["Flash"] = _l["The hub was deactivated. Customers no longer see it; its orders stay in history and report R2."].Value;
        return RedirectToAction(nameof(Index), new { show = "deactivated" });
    }

    private async Task<HubFormViewModel> FormAsync(int? id, HubInput input) => new()
    {
        Id = id,
        Input = input,
        Brands = await _hubs.GetBrandOptionsAsync(),
        CurrentLoad = id is null ? null : (await _hubs.GetDetailAsync(id.Value))?.Load,
        Policy = _policy
    };
}
