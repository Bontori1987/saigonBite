// Huy's Part 3 files rely on these. Names match branch merge/payment-and-data-layer:
// Order, OrderStatus, ActorRole, OrderStatusHistory, OrderLine, Payment  -> SaigonBite.Domain.Orders
// PaymentMethod, CustomerType (Local / ForeignTourist)                  -> SaigonBite.Domain.Pricing
// PaymentStatus, PaymentKind, strategies                                 -> SaigonBite.Domain.Payments
global using SaigonBite.Domain.Entities;
global using SaigonBite.Domain.Orders;
global using SaigonBite.Domain.Payments;
global using SaigonBite.Domain.Pricing;
global using SaigonBite.Web.Data;
global using SaigonBite.Web.Identity;
