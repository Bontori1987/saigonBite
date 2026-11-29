using SaigonBite.Domain.Payments;

namespace SaigonBite.Domain.Entities;

/// <summary>One payment attempt. DELETE this class if Duc's schema / Nhi's entities already have a Payment entity,
/// then adjust the property names used in SaigonBite.Web/Payments/PaymentService.cs.</summary>
public class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public PaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public string? Reference { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
