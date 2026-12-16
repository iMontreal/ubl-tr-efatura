using System.Globalization;
using System.Xml.Linq;
using UblTr.Engine.Domain;

namespace UblTr.Engine.Xml;

public static class UblNamespaces
{
    public static readonly XNamespace Invoice = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    public static readonly XNamespace Ext = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";
}

public static class UblTrXmlSerializer
{
    public static XDocument Serialize(CalculatedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        InvoiceDraft d = invoice.Draft;
        string currency = d.CurrencyCode.ToUpperInvariant();

        var root = new XElement(
            UblNamespaces.Invoice + "Invoice",
            new XAttribute(XNamespace.Xmlns + "cac", UblNamespaces.Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", UblNamespaces.Cbc),
            new XAttribute(XNamespace.Xmlns + "ext", UblNamespaces.Ext),
            new XElement(UblNamespaces.Ext + "UBLExtensions",
                new XElement(UblNamespaces.Ext + "UBLExtension",
                    new XElement(UblNamespaces.Ext + "ExtensionContent"))),
            Cbc("UBLVersionID", "2.1"),
            Cbc("CustomizationID", "TR1.2"),
            Cbc("ProfileID", d.Profile.ToString()),
            Cbc("ID", d.InvoiceId),
            Cbc("CopyIndicator", "false"),
            Cbc("UUID", d.Ettn.ToString("D")),
            Cbc("IssueDate", d.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            Cbc("IssueTime", d.IssueTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
            Cbc("InvoiceTypeCode", d.InvoiceType.ToString()));

        if (d.Notes is not null)
        {
            foreach (string note in d.Notes)
            {
                if (!string.IsNullOrWhiteSpace(note))
                {
                    root.Add(Cbc("Note", note.Trim()));
                }
            }
        }

        root.Add(Cbc("DocumentCurrencyCode", currency));
        root.Add(Cbc("LineCountNumeric", invoice.Lines.Count.ToString(CultureInfo.InvariantCulture)));
        root.Add(BuildPartyElement("AccountingSupplierParty", d.Supplier));
        root.Add(BuildPartyElement("AccountingCustomerParty", d.Customer));

        if (invoice.AllowanceTotalAmount > 0m)
        {
            root.Add(new XElement(
                UblNamespaces.Cac + "AllowanceCharge",
                Cbc("ChargeIndicator", "false"),
                Cbc("MultiplierFactorNumeric", Fmt4(d.DocumentDiscountRate / 100m)),
                Amount("Amount", currency, invoice.AllowanceTotalAmount),
                Amount("BaseAmount", currency, invoice.LineExtensionAmount)));
        }

        root.Add(BuildTaxTotal(invoice.TotalVatAmount, invoice.VatBreakdowns, currency));

        if (invoice.WithholdingBreakdowns.Count > 0)
        {
            root.Add(BuildWithholdingTaxTotal(invoice.TotalWithheldVatAmount, invoice.WithholdingBreakdowns, currency));
        }

        root.Add(new XElement(
            UblNamespaces.Cac + "LegalMonetaryTotal",
            Amount("LineExtensionAmount", currency, invoice.LineExtensionAmount),
            Amount("TaxExclusiveAmount", currency, invoice.TaxExclusiveAmount),
            Amount("TaxInclusiveAmount", currency, invoice.TaxInclusiveAmount),
            Amount("AllowanceTotalAmount", currency, invoice.AllowanceTotalAmount),
            Amount("PayableAmount", currency, invoice.PayableAmount)));

        foreach (CalculatedLine line in invoice.Lines)
        {
            root.Add(BuildInvoiceLine(line, currency));
        }

        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    public static string SerializeToString(CalculatedInvoice invoice)
    {
        XDocument doc = Serialize(invoice);
        return doc.Declaration + Environment.NewLine + doc.ToString(SaveOptions.None);
    }

    private static XElement BuildPartyElement(string wrapperName, PartyInfo p)
    {
        string schemeId = TurkishTaxIdValidator.Classify(p.TaxId) switch
        {
            TaxIdType.Tckn => "TCKN",
            TaxIdType.Vkn => "VKN",
            _ => p.TaxId.Trim().Length == 11 ? "TCKN" : "VKN"
        };

        var party = new XElement(
            UblNamespaces.Cac + "Party",
            new XElement(UblNamespaces.Cac + "PartyIdentification",
                new XElement(UblNamespaces.Cbc + "ID",
                    new XAttribute("schemeID", schemeId),
                    p.TaxId.Trim())),
            new XElement(UblNamespaces.Cac + "PartyName",
                Cbc("Name", p.Name.Trim())),
            new XElement(UblNamespaces.Cac + "PostalAddress",
                Cbc("StreetName", p.Street.Trim()),
                Cbc("CitySubdivisionName", p.District.Trim()),
                Cbc("CityName", p.City.Trim()),
                new XElement(UblNamespaces.Cac + "Country",
                    Cbc("IdentificationCode", p.CountryCode.Trim()),
                    Cbc("Name", p.CountryName.Trim()))));

        if (!string.IsNullOrWhiteSpace(p.TaxOffice))
        {
            party.Add(new XElement(
                UblNamespaces.Cac + "PartyTaxScheme",
                new XElement(UblNamespaces.Cac + "TaxScheme",
                    Cbc("Name", p.TaxOffice.Trim()))));
        }

        if (!string.IsNullOrWhiteSpace(p.Email))
        {
            party.Add(new XElement(
                UblNamespaces.Cac + "Contact",
                Cbc("ElectronicMail", p.Email.Trim())));
        }

        if (schemeId == "TCKN" && (!string.IsNullOrWhiteSpace(p.FirstName) || !string.IsNullOrWhiteSpace(p.FamilyName)))
        {
            party.Add(new XElement(
                UblNamespaces.Cac + "Person",
                Cbc("FirstName", p.FirstName ?? p.Name),
                Cbc("FamilyName", p.FamilyName ?? "-")));
        }

        return new XElement(UblNamespaces.Cac + wrapperName, party);
    }

    private static XElement BuildTaxTotal(decimal totalVat, IReadOnlyList<VatBreakdown> breakdowns, string currency)
    {
        var taxTotal = new XElement(
            UblNamespaces.Cac + "TaxTotal",
            Amount("TaxAmount", currency, totalVat));

        foreach (VatBreakdown v in breakdowns)
        {
            var category = new XElement(UblNamespaces.Cac + "TaxCategory");
            if (!string.IsNullOrWhiteSpace(v.ExemptionReasonCode))
            {
                category.Add(Cbc("TaxExemptionReasonCode", v.ExemptionReasonCode));
            }
            if (!string.IsNullOrWhiteSpace(v.ExemptionReason))
            {
                category.Add(Cbc("TaxExemptionReason", v.ExemptionReason));
            }

            category.Add(new XElement(
                UblNamespaces.Cac + "TaxScheme",
                Cbc("Name", "KDV"),
                Cbc("TaxTypeCode", "0015")));

            taxTotal.Add(new XElement(
                UblNamespaces.Cac + "TaxSubtotal",
                Amount("TaxableAmount", currency, v.TaxableAmount),
                Amount("TaxAmount", currency, v.VatAmount),
                Cbc("Percent", Fmt2(v.VatRate)),
                category));
        }

        return taxTotal;
    }

    private static XElement BuildWithholdingTaxTotal(
        decimal totalWithheld,
        IReadOnlyList<WithholdingBreakdown> breakdowns,
        string currency)
    {
        var whTotal = new XElement(
            UblNamespaces.Cac + "WithholdingTaxTotal",
            Amount("TaxAmount", currency, totalWithheld));

        foreach (WithholdingBreakdown wh in breakdowns)
        {
            whTotal.Add(new XElement(
                UblNamespaces.Cac + "TaxSubtotal",
                Amount("TaxableAmount", currency, wh.BaseVatAmount),
                Amount("TaxAmount", currency, wh.WithheldAmount),
                Cbc("Percent", Fmt2(wh.Percent)),
                new XElement(UblNamespaces.Cac + "TaxCategory",
                    new XElement(UblNamespaces.Cac + "TaxScheme",
                        Cbc("Name", wh.Description),
                        Cbc("TaxTypeCode", wh.Code)))));
        }

        return whTotal;
    }

    private static XElement BuildInvoiceLine(CalculatedLine line, string currency)
    {
        var el = new XElement(
            UblNamespaces.Cac + "InvoiceLine",
            Cbc("ID", line.LineNumber.ToString(CultureInfo.InvariantCulture)),
            new XElement(UblNamespaces.Cbc + "InvoicedQuantity",
                new XAttribute("unitCode", line.UnitCode),
                FmtQty(line.Quantity)),
            Amount("LineExtensionAmount", currency, line.NetLineAmount));

        if (line.DiscountAmount > 0m)
        {
            el.Add(new XElement(
                UblNamespaces.Cac + "AllowanceCharge",
                Cbc("ChargeIndicator", "false"),
                Cbc("MultiplierFactorNumeric", Fmt4(line.DiscountRate / 100m)),
                Amount("Amount", currency, line.DiscountAmount),
                Amount("BaseAmount", currency, line.GrossAmount)));
        }

        var vatCategory = new XElement(UblNamespaces.Cac + "TaxCategory");
        if (!string.IsNullOrWhiteSpace(line.ExemptionReasonCode))
        {
            vatCategory.Add(Cbc("TaxExemptionReasonCode", line.ExemptionReasonCode));
        }
        if (!string.IsNullOrWhiteSpace(line.ExemptionReason))
        {
            vatCategory.Add(Cbc("TaxExemptionReason", line.ExemptionReason));
        }
        vatCategory.Add(new XElement(
            UblNamespaces.Cac + "TaxScheme",
            Cbc("Name", "KDV"),
            Cbc("TaxTypeCode", "0015")));

        el.Add(new XElement(
            UblNamespaces.Cac + "TaxTotal",
            Amount("TaxAmount", currency, line.VatAmount),
            new XElement(UblNamespaces.Cac + "TaxSubtotal",
                Amount("TaxableAmount", currency, line.TaxableAmount),
                Amount("TaxAmount", currency, line.VatAmount),
                Cbc("Percent", Fmt2(line.VatRate)),
                vatCategory)));

        if (line.Withholding is not null && line.WithheldVatAmount > 0m)
        {
            el.Add(new XElement(
                UblNamespaces.Cac + "WithholdingTaxTotal",
                Amount("TaxAmount", currency, line.WithheldVatAmount),
                new XElement(UblNamespaces.Cac + "TaxSubtotal",
                    Amount("TaxableAmount", currency, line.VatAmount),
                    Amount("TaxAmount", currency, line.WithheldVatAmount),
                    Cbc("Percent", Fmt2(line.Withholding.Percent)),
                    new XElement(UblNamespaces.Cac + "TaxCategory",
                        new XElement(UblNamespaces.Cac + "TaxScheme",
                            Cbc("Name", line.Withholding.Description),
                            Cbc("TaxTypeCode", line.Withholding.Code))))));
        }

        var item = new XElement(UblNamespaces.Cac + "Item", Cbc("Name", line.ItemName));
        if (!string.IsNullOrWhiteSpace(line.SellerItemCode))
        {
            item.Add(new XElement(
                UblNamespaces.Cac + "SellersItemIdentification",
                Cbc("ID", line.SellerItemCode)));
        }
        el.Add(item);

        el.Add(new XElement(
            UblNamespaces.Cac + "Price",
            Amount("PriceAmount", currency, line.UnitPrice)));

        return el;
    }

    private static XElement Cbc(string name, string value) =>
        new(UblNamespaces.Cbc + name, value);

    private static XElement Amount(string name, string currency, decimal value) =>
        new(UblNamespaces.Cbc + name, new XAttribute("currencyID", currency), Fmt2(value));

    private static string Fmt2(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Fmt4(decimal value) =>
        value.ToString("0.0000", CultureInfo.InvariantCulture);

    private static string FmtQty(decimal value) =>
        value.ToString("0.####", CultureInfo.InvariantCulture);
}
