using BratnavaFC.Domain.Enums;

namespace BratnavaFC.Domain.Dtos.Payments;

public sealed class ExtraChargePaymentDto
{
    public Guid          PlayerId       { get; init; }
    public string        PlayerName     { get; init; } = string.Empty;
    public decimal       Amount         { get; init; }
    public decimal       Discount       { get; init; }
    public decimal       FinalAmount    { get; init; }
    public string?       DiscountReason { get; init; }
    public PaymentStatus Status         { get; init; }
    public DateTime?     PaidAt         { get; init; }
    public bool          HasProof       { get; init; }
    public string?       ProofFileName  { get; init; }
    public bool? EventIncludesPlayer { get; init; }
    public int? EventGuestCount { get; init; }
    public decimal? EventUnitAmount { get; init; }
}
