using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SaigonBite.Business.Options;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Hubs;

public enum LoadBadge { Quiet, Normal, Full }

/// <summary>A hub's load at one moment (FR9).</summary>
public sealed record HubLoad(int ActiveOrders, int Capacity, decimal Percent, LoadBadge Badge)
{
    /// <summary>BR8: a Full hub refuses new orders (FR22).</summary>
    public bool AcceptsNewOrders => Badge != LoadBadge.Full;

    /// <summary>BR7: a Quiet hub gives the Quiet Kitchen discount (FR26).</summary>
    public bool QuietDiscountApplies => Badge == LoadBadge.Quiet;
}

/// <summary>
/// The single place where hub load and the Quiet / Normal / Full badge are computed (BR7, BR8).
/// Used by the UC2 hub list, UC1 pricing and checkout, the kitchen queue and report R2, so they never disagree.
/// </summary>
public interface IHubLoadCalculator
{
    /// <summary>Pure rule: classify a load from the active order count and the capacity.</summary>
    HubLoad Classify(int activeOrders, int capacity);

    Task<HubLoad> GetLoadAsync(int hubId);

    /// <summary>Loads of several hubs in one round trip (NFR1). Deactivated hubs are included.</summary>
    Task<IReadOnlyDictionary<int, HubLoad>> GetLoadsAsync(IEnumerable<int> hubIds);
}

public sealed class HubLoadCalculator : IHubLoadCalculator
{
    private readonly AppDbContext _db;
    private readonly PricingPolicy _policy;

    public HubLoadCalculator(AppDbContext db, IOptions<PricingPolicy> policy)
    {
        _db = db;
        _policy = policy.Value;
    }

    public HubLoad Classify(int activeOrders, int capacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity), "Kitchen capacity must be at least 1 (A-06).");
        if (activeOrders < 0) throw new ArgumentOutOfRangeException(nameof(activeOrders));

        // A-06: compare exactly in integers (active x 100 against threshold x capacity), so 30% and 90% are never
        // missed by a floating-point error. The percentage is only for display, rounded to one decimal.
        var scaled = (long)activeOrders * 100;
        var badge = scaled < (long)_policy.QuietBelowPercent * capacity ? LoadBadge.Quiet
                  : scaled >= (long)_policy.FullFromPercent * capacity ? LoadBadge.Full
                  : LoadBadge.Normal;
        var percent = Math.Round(activeOrders * 100m / capacity, 1, MidpointRounding.AwayFromZero);
        return new HubLoad(activeOrders, capacity, percent, badge);
    }

    public async Task<HubLoad> GetLoadAsync(int hubId)
    {
        var loads = await GetLoadsAsync(new[] { hubId });
        return loads.TryGetValue(hubId, out var load) ? load : throw new KeyNotFoundException($"Hub {hubId} not found.");
    }

    public async Task<IReadOnlyDictionary<int, HubLoad>> GetLoadsAsync(IEnumerable<int> hubIds)
    {
        var ids = hubIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, HubLoad>();

        var capacities = await _db.Hubs.IgnoreQueryFilters().AsNoTracking()
            .Where(h => ids.Contains(h.Id))
            .Select(h => new { h.Id, h.KitchenCapacity })
            .ToListAsync();

        // FR9: only Confirmed and Preparing count; Placed orders are not counted (A-07).
        var loadStates = OrderStatusRules.LoadStates;
        var active = await _db.Orders.AsNoTracking()
            .Where(o => ids.Contains(o.HubId) && loadStates.Contains(o.Status))
            .GroupBy(o => o.HubId)
            .Select(g => new { HubId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.HubId, x => x.Count);

        return capacities.ToDictionary(c => c.Id, c => Classify(active.GetValueOrDefault(c.Id), c.KitchenCapacity));
    }
}
