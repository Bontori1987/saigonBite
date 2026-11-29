namespace SaigonBite.Domain.Payments;

public sealed class PaymentStrategyResolver(IEnumerable<IPaymentStrategy> strategies)
{
    private readonly Dictionary<PaymentMethod, IPaymentStrategy> _map = strategies.ToDictionary(s => s.Method);

    /// <summary>Methods to show on the payment screen for this customer type (FR33).</summary>
    public IReadOnlyList<PaymentMethod> MethodsFor(CustomerType customerType) =>
        _map.Values.Where(s => s.AllowedFor.Contains(customerType)).Select(s => s.Method).OrderBy(m => (int)m).ToList();

    /// <summary>BR13: the server rejects a method that is not in the customer's set, even if the request was forged.</summary>
    public IPaymentStrategy Resolve(PaymentMethod method, CustomerType customerType) =>
        _map.TryGetValue(method, out var s) && s.AllowedFor.Contains(customerType)
            ? s
            : throw new InvalidPaymentMethodException(method, customerType);
}
