using System.Globalization;
using System.Xml.Linq;
using UblTr.Engine.Domain;

namespace UblTr.Engine.Xml;

public sealed record ParsedParty(
    string? SchemeId,
    string? TaxId,
    string? Name,
    string? City,
    string? District,
    string? TaxOffice);

public sealed record ParsedLine(
    string? LineId,
    string? ItemName,
    decimal Quantity,
    string? UnitCode,
    decimal UnitPrice,
    decimal LineExtensionAmount,
    decimal VatRate,
    decimal VatAmount,
    string? ExemptionReasonCode,
    string? ExemptionReason,
    decimal WithheldVatAmount);

public sealed record ParsedInvoice(
    string? UblVersionId,
    string? CustomizationId,
    string? ProfileId,
    string? InvoiceId,
    string? Uuid,
    string? IssueDate,
    string? InvoiceTypeCode,
    string? CurrencyCode,
    int? LineCountNumeric,
    ParsedParty? Supplier,
    ParsedParty? Customer,
    decimal? LineExtensionAmount,
    decimal? AllowanceTotalAmount,
    decimal? TaxExclusiveAmount,
    decimal? TaxInclusiveAmount,
    decimal? PayableAmount,
    decimal? TotalVatAmount,
    decimal? TotalWithheldVatAmount,
    IReadOnlyList<VatBreakdown> VatBreakdowns,
    IReadOnlyList<ParsedLine> Lines);

public static class UblTrXmlParser
{
    public static ParsedInvoice Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            throw new FormatException("XML içeriği boş olamaz.");
        }

        XDocument doc = XDocument.Parse(xml);
        return Parse(doc);
    }

    public static ParsedInvoice Parse(XDocument doc)
    {
        XElement root = doc.Root ?? throw new FormatException("XML kök düğümü yok.");
        if (root.Name != UblNamespaces.Invoice + "Invoice")
        {
            throw new FormatException($"Beklenen kök eleman 'Invoice', gelen '{root.Name}'.");
        }

        XElement? legal = root.Element(UblNamespaces.Cac + "LegalMonetaryTotal");
        XElement? taxTotal = root.Element(UblNamespaces.Cac + "TaxTotal");
        XElement? whTotal = root.Element(UblNamespaces.Cac + "WithholdingTaxTotal");

        var vatBreakdowns = new List<VatBreakdown>();
        if (taxTotal is not null)
        {
            foreach (XElement sub in taxTotal.Elements(UblNamespaces.Cac + "TaxSubtotal"))
            {
                XElement? cat = sub.Element(UblNamespaces.Cac + "TaxCategory");
                vatBreakdowns.Add(new VatBreakdown(
                    ParseDecimal(Val(sub, "Percent")) ?? 0m,
                    ParseDecimal(Val(sub, "TaxableAmount")) ?? 0m,
                    ParseDecimal(Val(sub, "TaxAmount")) ?? 0m,
                    Val(cat, "TaxExemptionReasonCode"),
                    Val(cat, "TaxExemptionReason")));
            }
        }

        var lines = new List<ParsedLine>();
        foreach (XElement lineEl in root.Elements(UblNamespaces.Cac + "InvoiceLine"))
        {
            XElement? qtyEl = lineEl.Element(UblNamespaces.Cbc + "InvoicedQuantity");
            XElement? lineTax = lineEl.Element(UblNamespaces.Cac + "TaxTotal");
            XElement? lineTaxSub = lineTax?.Element(UblNamespaces.Cac + "TaxSubtotal");
            XElement? lineCat = lineTaxSub?.Element(UblNamespaces.Cac + "TaxCategory");
            XElement? lineWh = lineEl.Element(UblNamespaces.Cac + "WithholdingTaxTotal");
            XElement? item = lineEl.Element(UblNamespaces.Cac + "Item");
            XElement? price = lineEl.Element(UblNamespaces.Cac + "Price");

            lines.Add(new ParsedLine(
                Val(lineEl, "ID"),
                Val(item, "Name"),
                ParseDecimal(qtyEl?.Value) ?? 0m,
                qtyEl?.Attribute("unitCode")?.Value,
                ParseDecimal(Val(price, "PriceAmount")) ?? 0m,
                ParseDecimal(Val(lineEl, "LineExtensionAmount")) ?? 0m,
                ParseDecimal(Val(lineTaxSub, "Percent")) ?? 0m,
                ParseDecimal(Val(lineTax, "TaxAmount")) ?? 0m,
                Val(lineCat, "TaxExemptionReasonCode"),
                Val(lineCat, "TaxExemptionReason"),
                ParseDecimal(Val(lineWh, "TaxAmount")) ?? 0m));
        }

        return new ParsedInvoice(
            Val(root, "UBLVersionID"),
            Val(root, "CustomizationID"),
            Val(root, "ProfileID"),
            Val(root, "ID"),
            Val(root, "UUID"),
            Val(root, "IssueDate"),
            Val(root, "InvoiceTypeCode"),
            Val(root, "DocumentCurrencyCode"),
            ParseInt(Val(root, "LineCountNumeric")),
            ParseParty(root.Element(UblNamespaces.Cac + "AccountingSupplierParty")),
            ParseParty(root.Element(UblNamespaces.Cac + "AccountingCustomerParty")),
            ParseDecimal(Val(legal, "LineExtensionAmount")),
            ParseDecimal(Val(legal, "AllowanceTotalAmount")),
            ParseDecimal(Val(legal, "TaxExclusiveAmount")),
            ParseDecimal(Val(legal, "TaxInclusiveAmount")),
            ParseDecimal(Val(legal, "PayableAmount")),
            ParseDecimal(Val(taxTotal, "TaxAmount")),
            ParseDecimal(Val(whTotal, "TaxAmount")),
            vatBreakdowns,
            lines);
    }

    private static ParsedParty? ParseParty(XElement? wrapper)
    {
        XElement? party = wrapper?.Element(UblNamespaces.Cac + "Party");
        if (party is null)
        {
            return null;
        }

        XElement? idEl = party.Element(UblNamespaces.Cac + "PartyIdentification")?.Element(UblNamespaces.Cbc + "ID");
        XElement? addr = party.Element(UblNamespaces.Cac + "PostalAddress");
        XElement? taxScheme = party.Element(UblNamespaces.Cac + "PartyTaxScheme")?.Element(UblNamespaces.Cac + "TaxScheme");
        XElement? nameEl = party.Element(UblNamespaces.Cac + "PartyName");

        return new ParsedParty(
            idEl?.Attribute("schemeID")?.Value,
            idEl?.Value?.Trim(),
            Val(nameEl, "Name"),
            Val(addr, "CityName"),
            Val(addr, "CitySubdivisionName"),
            Val(taxScheme, "Name"));
    }

    private static string? Val(XElement? parent, string cbcLocalName) =>
        parent?.Element(UblNamespaces.Cbc + cbcLocalName)?.Value?.Trim();

    private static decimal? ParseDecimal(string? s) =>
        decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal v) ? v : null;

    private static int? ParseInt(string? s) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;
}
