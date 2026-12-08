// ---------------------------------------------------------------------------
// Version  : 1.0  (8 Dec 2026, M1 (Hua Thuc Nhi))
// Purpose  : Change Request - add ZaloPay as a sixth payment method (FR33, BR13).
//            Written as one new class so that no existing payment strategy is
//            opened. Evidence for NFR2(b); see report section 3.3.
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Payments;

/// <summary>
/// Local Customers only (BR13), with the same simulated gateway behaviour as the other
/// online methods. It inherits Charge and Refund from SimulatedOnlineStrategy, so the
/// class declares only what makes ZaloPay different: its method and who may use it.
/// </summary>
public sealed class ZaloPayPayment(IMockPaymentGateway gateway) : SimulatedOnlineStrategy(gateway)
{
    public override PaymentMethod Method => PaymentMethod.ZaloPay;
    public override IReadOnlySet<CustomerType> AllowedFor => PaymentSets.LocalOnly;
}
