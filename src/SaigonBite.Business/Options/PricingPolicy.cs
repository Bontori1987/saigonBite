namespace SaigonBite.Business.Options;

/// <summary>
/// Every number of the business rules in one options object (section 2.5, "Location of the pricing rules").
/// Bound from the "PricingPolicy" section of appsettings.json. The pricing owner (523C0021) adds the
/// remaining fields (fee bands, rush hours, COD limit) here.
/// </summary>
public class PricingPolicy
{
    public const string Section = "PricingPolicy";

    /// <summary>BR7: a hub below this load % is Quiet and gives the Quiet Kitchen discount.</summary>
    public int QuietBelowPercent { get; set; } = 30;

    /// <summary>BR8: a hub at or above this load % is Full and refuses new orders.</summary>
    public int FullFromPercent { get; set; } = 90;

    /// <summary>BR7: Quiet Kitchen discount rate applied to S.</summary>
    public decimal QuietDiscountRate { get; set; } = 0.10m;

    /// <summary>A-06: allowed kitchen capacity.</summary>
    public int MinCapacity { get; set; } = 1;
    public int MaxCapacity { get; set; } = 200;

    /// <summary>BR5: heavy-rain surcharge in VND.</summary>
    public decimal HeavyRainSurcharge { get; set; } = 10_000m;
}
