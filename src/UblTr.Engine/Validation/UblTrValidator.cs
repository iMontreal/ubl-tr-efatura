using System.Text.RegularExpressions;
using System.Xml.Linq;
using UblTr.Engine.Domain;
using UblTr.Engine.Xml;

namespace UblTr.Engine.Validation;

public static partial class UblTrValidator
{
    private static readonly HashSet<string> AllowedProfiles = new(StringComparer.Ordinal)
    {
        "TEMELFATURA", "TICARIFATURA", "EARSIVFATURA", "IHRACAT", "YOLCUBERABERFATURA", "KAMU", "HKS"
    };

    private static readonly HashSet<string> AllowedTypes = new(StringComparer.Ordinal)
    {
        "SATIS", "IADE", "TEVKIFAT", "ISTISNA", "OZELMATRAH", "IHRACKAYITLI", "SGK"
    };

    private static readonly HashSet<decimal> StandardTurkishVatRates = [0m, 1m, 8m, 10m, 18m, 20m];

    [GeneratedRegex("^[A-Z0-9]{3}20[0-9]{2}[0-9]{9}$", RegexOptions.CultureInvariant)]
    private static partial Regex InvoiceSerialRegex();

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyRegex();

    public static ValidationResult ValidateXml(string xml)
    {
        try
        {
            XDocument doc = XDocument.Parse(xml);
            ParsedInvoice parsed = UblTrXmlParser.Parse(doc);
            return ValidateParsed(parsed);
        }
        catch (Exception ex)
        {
            return new ValidationResult(
                false,
                [new ValidationIssue(ValidationSeverity.Error, "XML_PARSE", "Xml", ex.Message)]);
        }
    }

    public static ValidationResult ValidateParsed(ParsedInvoice inv)
    {
        var issues = new List<ValidationIssue>();

        if (!string.Equals(inv.UblVersionId, "2.1", StringComparison.Ordinal))
        {
            issues.Add(Err("UBL_VERSION", "UBLVersionID", $"UBLVersionID '2.1' olmalıdır (bulunan: '{inv.UblVersionId ?? "-"}')."));
        }

        if (!string.Equals(inv.CustomizationId, "TR1.2", StringComparison.Ordinal))
        {
            issues.Add(Err("CUSTOMIZATION_ID", "CustomizationID", $"CustomizationID 'TR1.2' olmalıdır (bulunan: '{inv.CustomizationId ?? "-"}')."));
        }

        if (string.IsNullOrWhiteSpace(inv.ProfileId) || !AllowedProfiles.Contains(inv.ProfileId))
        {
            issues.Add(Err("PROFILE_ID", "ProfileID", $"Geçersiz fatura senaryosu: '{inv.ProfileId ?? "-"}'."));
        }

        if (string.IsNullOrWhiteSpace(inv.InvoiceTypeCode) || !AllowedTypes.Contains(inv.InvoiceTypeCode))
        {
            issues.Add(Err("INVOICE_TYPE", "InvoiceTypeCode", $"Geçersiz fatura tipi: '{inv.InvoiceTypeCode ?? "-"}'."));
        }

        if (string.IsNullOrWhiteSpace(inv.InvoiceId) || !InvoiceSerialRegex().IsMatch(inv.InvoiceId))
        {
            issues.Add(Err("INVOICE_ID", "ID", "Fatura numarası 16 karakterli GİB formatında olmalıdır (ör. GIB2026000000001)."));
        }

        if (!Guid.TryParse(inv.Uuid, out Guid parsedGuid) || parsedGuid == Guid.Empty)
        {
            issues.Add(Err("UUID_INVALID", "UUID", "ETTN geçerli bir GUID olmalıdır."));
        }

        if (!DateOnly.TryParseExact(inv.IssueDate, "yyyy-MM-dd", out _))
        {
            issues.Add(Err("ISSUE_DATE", "IssueDate", "Düzenleme tarihi yyyy-MM-dd biçiminde olmalıdır."));
        }

        if (string.IsNullOrWhiteSpace(inv.CurrencyCode) || !CurrencyRegex().IsMatch(inv.CurrencyCode))
        {
            issues.Add(Err("CURRENCY", "DocumentCurrencyCode", "Para birimi 3 harfli ISO kodu olmalıdır (ör. TRY, EUR)."));
        }

        ValidateParty("AccountingSupplierParty", inv.Supplier, issues);
        ValidateParty("AccountingCustomerParty", inv.Customer, issues);

        if (inv.Lines.Count == 0)
        {
            issues.Add(Err("LINES_EMPTY", "InvoiceLine", "En az bir fatura kalemi bulunmalıdır."));
        }
        else if (inv.LineCountNumeric != inv.Lines.Count)
        {
            issues.Add(Err("LINE_COUNT_MISMATCH", "LineCountNumeric",
                $"LineCountNumeric ({inv.LineCountNumeric?.ToString() ?? "-"}) satır sayısıyla ({inv.Lines.Count}) eşleşmiyor."));
        }

        if (inv.LineExtensionAmount is decimal lea &&
            inv.AllowanceTotalAmount is decimal ata &&
            inv.TaxExclusiveAmount is decimal tea)
        {
            if (Math.Abs((lea - ata) - tea) > 0.01m)
            {
                issues.Add(Err("TAX_EXCLUSIVE_MISMATCH", "TaxExclusiveAmount",
                    $"TaxExclusiveAmount ({tea:0.00}) != LineExtensionAmount ({lea:0.00}) - AllowanceTotalAmount ({ata:0.00})."));
            }

            decimal lineSum = inv.Lines.Sum(l => l.LineExtensionAmount);
            if (Math.Abs(lineSum - lea) > 0.02m)
            {
                issues.Add(Err("LINE_EXTENSION_SUM", "LineExtensionAmount",
                    $"Kalem toplamları ({lineSum:0.00}) belge LineExtensionAmount ({lea:0.00}) ile uyuşmuyor."));
            }
        }
        else
        {
            issues.Add(Err("MONETARY_MISSING", "LegalMonetaryTotal", "LegalMonetaryTotal zorunlu tutarları eksik."));
        }

        if (inv.TaxExclusiveAmount is decimal ex &&
            inv.TotalVatAmount is decimal vat &&
            inv.TaxInclusiveAmount is decimal inc &&
            inv.PayableAmount is decimal pay)
        {
            if (Math.Abs((ex + vat) - inc) > 0.02m)
            {
                issues.Add(Err("TAX_INCLUSIVE_MISMATCH", "TaxInclusiveAmount",
                    $"TaxInclusiveAmount ({inc:0.00}) != TaxExclusiveAmount ({ex:0.00}) + TaxAmount ({vat:0.00})."));
            }

            decimal wh = inv.TotalWithheldVatAmount ?? 0m;
            if (Math.Abs((inc - wh) - pay) > 0.02m)
            {
                issues.Add(Err("PAYABLE_MISMATCH", "PayableAmount",
                    $"PayableAmount ({pay:0.00}) != TaxInclusiveAmount ({inc:0.00}) - WithholdingTax ({wh:0.00})."));
            }
        }
        else
        {
            issues.Add(Err("TAX_OR_PAYABLE_MISSING", "TaxTotal", "TaxTotal veya PayableAmount eksik."));
        }

        if (string.Equals(inv.InvoiceTypeCode, "ISTISNA", StringComparison.Ordinal))
        {
            bool hasExemption = inv.VatBreakdowns.Any(b =>
                b.VatRate == 0m &&
                !string.IsNullOrWhiteSpace(b.ExemptionReasonCode) &&
                !string.IsNullOrWhiteSpace(b.ExemptionReason));

            if (!hasExemption)
            {
                issues.Add(Err("ISTISNA_REASON", "TaxCategory",
                    "ISTISNA faturasında 0% KDV satırı için TaxExemptionReasonCode ve TaxExemptionReason zorunludur."));
            }
        }

        if (string.Equals(inv.InvoiceTypeCode, "TEVKIFAT", StringComparison.Ordinal) &&
            (inv.TotalWithheldVatAmount is null || inv.TotalWithheldVatAmount <= 0m))
        {
            issues.Add(Err("TEVKIFAT_MISSING", "WithholdingTaxTotal",
                "TEVKIFAT faturasında pozitif WithholdingTaxTotal bulunmalıdır."));
        }

        foreach (ParsedLine line in inv.Lines)
        {
            if (!StandardTurkishVatRates.Contains(line.VatRate))
            {
                issues.Add(new ValidationIssue(ValidationSeverity.Warning, "UNUSUAL_VAT_RATE",
                    $"InvoiceLine[{line.LineId}].Percent",
                    $"Türkiye standart KDV oranları (0, 1, 10, 20) dışında oran kullanıldı: {line.VatRate}%."));
            }
        }

        return new ValidationResult(issues.All(i => i.Severity != ValidationSeverity.Error), issues);
    }

    private static void ValidateParty(string role, ParsedParty? party, List<ValidationIssue> issues)
    {
        if (party is null)
        {
            issues.Add(Err("PARTY_MISSING", role, $"{role} eksik."));
            return;
        }

        if (string.IsNullOrWhiteSpace(party.Name))
        {
            issues.Add(Err("PARTY_NAME", $"{role}.PartyName", $"{role} unvanı boş olamaz."));
        }

        if (string.Equals(party.SchemeId, "VKN", StringComparison.Ordinal))
        {
            if (!TurkishTaxIdValidator.IsValidVkn(party.TaxId))
            {
                issues.Add(Err("INVALID_VKN", $"{role}.ID", $"Geçersiz VKN kontrol basamağı: '{party.TaxId ?? "-"}'."));
            }
        }
        else if (string.Equals(party.SchemeId, "TCKN", StringComparison.Ordinal))
        {
            if (!TurkishTaxIdValidator.IsValidTckn(party.TaxId))
            {
                issues.Add(Err("INVALID_TCKN", $"{role}.ID", $"Geçersiz TCKN kontrol basamağı: '{party.TaxId ?? "-"}'."));
            }
        }
        else
        {
            issues.Add(Err("INVALID_SCHEME_ID", $"{role}.ID", $"schemeID 'VKN' veya 'TCKN' olmalıdır (bulunan: '{party.SchemeId ?? "-"}')."));
        }
    }

    private static ValidationIssue Err(string code, string field, string message) =>
        new(ValidationSeverity.Error, code, field, message);
}
