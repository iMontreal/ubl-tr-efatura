namespace UblTr.Engine.Domain;

public enum InvoiceProfile
{
    TEMELFATURA,
    TICARIFATURA,
    EARSIVFATURA,
    IHRACAT,
    KAMU
}

public enum InvoiceType
{
    SATIS,
    IADE,
    TEVKIFAT,
    ISTISNA,
    OZELMATRAH,
    IHRACKAYITLI
}

public sealed record WithholdingRate(
    string Code,
    string Description,
    int Numerator,
    int Denominator)
{
    public decimal Percent => Math.Round((decimal)Numerator * 100m / Denominator, 2, MidpointRounding.AwayFromZero);

    public static readonly WithholdingRate CleaningServices = new("604", "Temizlik, çevre ve bahçe bakım hizmetleri", 9, 10);
    public static readonly WithholdingRate SecurityServices = new("607", "Özel güvenlik hizmetleri", 9, 10);
    public static readonly WithholdingRate ConstructionWorks = new("601", "Yapım işleri ile bu işlerle birlikte ifa edilen mühendislik-mimarlık ve etüt-proje hizmetleri", 4, 10);
    public static readonly WithholdingRate ConsultingAuditing = new("602", "Etüt, plan-proje, danışmanlık, denetim ve benzeri hizmetler", 9, 10);
    public static readonly WithholdingRate FreightTransport = new("624", "Yük taşımacılığı hizmeti", 2, 10);
    public static readonly WithholdingRate CommercialAdvertising = new("625", "Ticari reklam hizmetleri", 3, 10);
    public static readonly WithholdingRate IronSteelProducts = new("627", "Demir-çelik ürünlerinin teslimi", 5, 10);
}

public sealed record PartyInfo(
    string TaxId,
    string Name,
    string? TaxOffice,
    string Street,
    string District,
    string City,
    string CountryName = "Türkiye",
    string CountryCode = "TR",
    string? FirstName = null,
    string? FamilyName = null,
    string? Email = null,
    string? Website = null);

public sealed record InvoiceLineRequest(
    string ItemName,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal VatRate,
    decimal DiscountRate = 0m,
    string? SellerItemCode = null,
    string? ExemptionReasonCode = null,
    string? ExemptionReason = null,
    WithholdingRate? Withholding = null);

public sealed record InvoiceDraft(
    string InvoiceId,
    Guid Ettn,
    DateOnly IssueDate,
    TimeOnly IssueTime,
    InvoiceProfile Profile,
    InvoiceType InvoiceType,
    string CurrencyCode,
    PartyInfo Supplier,
    PartyInfo Customer,
    IReadOnlyList<InvoiceLineRequest> Lines,
    decimal DocumentDiscountRate = 0m,
    IReadOnlyList<string>? Notes = null);

public sealed record CalculatedLine(
    int LineNumber,
    string ItemName,
    string? SellerItemCode,
    decimal Quantity,
    string UnitCode,
    decimal UnitPrice,
    decimal GrossAmount,
    decimal DiscountRate,
    decimal DiscountAmount,
    decimal NetLineAmount,
    decimal DocumentDiscountAllocated,
    decimal TaxableAmount,
    decimal VatRate,
    decimal VatAmount,
    string? ExemptionReasonCode,
    string? ExemptionReason,
    WithholdingRate? Withholding,
    decimal WithheldVatAmount);

public sealed record VatBreakdown(
    decimal VatRate,
    decimal TaxableAmount,
    decimal VatAmount,
    string? ExemptionReasonCode,
    string? ExemptionReason);

public sealed record WithholdingBreakdown(
    string Code,
    string Description,
    decimal Percent,
    decimal BaseVatAmount,
    decimal WithheldAmount);

public sealed record CalculatedInvoice(
    InvoiceDraft Draft,
    IReadOnlyList<CalculatedLine> Lines,
    IReadOnlyList<VatBreakdown> VatBreakdowns,
    IReadOnlyList<WithholdingBreakdown> WithholdingBreakdowns,
    decimal LineExtensionAmount,
    decimal AllowanceTotalAmount,
    decimal TaxExclusiveAmount,
    decimal TotalVatAmount,
    decimal TotalWithheldVatAmount,
    decimal TaxInclusiveAmount,
    decimal PayableAmount);

public enum ValidationSeverity
{
    Error,
    Warning
}

public sealed record ValidationIssue(
    ValidationSeverity Severity,
    string Code,
    string Field,
    string Message);

public sealed record ValidationResult(
    bool IsValid,
    IReadOnlyList<ValidationIssue> Issues);
