using UblTr.Engine.Calculation;
using UblTr.Engine.Domain;

namespace UblTr.Tests;

public class TaxIdAndCalculatorTests
{
    [Theory]
    [InlineData("3230512384", true)]
    [InlineData("1234567890", true)]
    [InlineData("9999999994", true)]
    [InlineData("3230512385", false)]
    [InlineData("123456789", false)]
    [InlineData("12345A7890", false)]
    public void VknValidation_EnforcesGibChecksum(string candidate, bool expected)
    {
        Assert.Equal(expected, TurkishTaxIdValidator.IsValidVkn(candidate));
    }

    [Theory]
    [InlineData("10000000146", true)]
    [InlineData("11111111110", true)]
    [InlineData("01000000146", false)]
    [InlineData("10000000156", false)]
    [InlineData("10000000147", false)]
    [InlineData("1000000014", false)]
    public void TcknValidation_EnforcesEleventhAndTenthDigitRules(string candidate, bool expected)
    {
        Assert.Equal(expected, TurkishTaxIdValidator.IsValidTckn(candidate));
    }

    [Fact]
    public void Calculator_HandlesMixedVatAndDocumentDiscountWithoutKurusDrift()
    {
        var draft = new InvoiceDraft(
            InvoiceId: "ABC2026000000042",
            Ettn: Guid.NewGuid(),
            IssueDate: new DateOnly(2026, 12, 16),
            IssueTime: new TimeOnly(10, 15, 0),
            Profile: InvoiceProfile.TICARIFATURA,
            InvoiceType: InvoiceType.SATIS,
            CurrencyCode: "TRY",
            Supplier: new PartyInfo("3230512384", "Satıcı A.Ş.", "Kadıköy", "Cadde 1", "Kadıköy", "İstanbul"),
            Customer: new PartyInfo("10000000146", "Ahmet Yılmaz", null, "Sokak 2", "Çankaya", "Ankara", FirstName: "Ahmet", FamilyName: "Yılmaz"),
            Lines:
            [
                new InvoiceLineRequest("Temel Gıda Koli", 3m, "C62", 333.33m, 1m),
                new InvoiceLineRequest("Ambalaj Sarf", 7m, "C62", 142.85m, 10m, DiscountRate: 5m),
                new InvoiceLineRequest("Montaj Hizmeti", 2m, "HUR", 950.00m, 20m)
            ],
            DocumentDiscountRate: 3.33m);

        CalculatedInvoice calc = InvoiceCalculator.Calculate(draft);

        Assert.Equal(calc.LineExtensionAmount - calc.AllowanceTotalAmount, calc.TaxExclusiveAmount);
        Assert.Equal(calc.TaxExclusiveAmount, calc.Lines.Sum(l => l.TaxableAmount));
        Assert.Equal(calc.TaxExclusiveAmount, calc.VatBreakdowns.Sum(v => v.TaxableAmount));
        Assert.Equal(3, calc.VatBreakdowns.Count);
        Assert.Equal(calc.TaxExclusiveAmount + calc.TotalVatAmount, calc.TaxInclusiveAmount);
        Assert.Equal(calc.TaxInclusiveAmount, calc.PayableAmount);
    }

    [Fact]
    public void Calculator_ComputesWithholdingTaxAndReducesPayableAmount()
    {
        var draft = new InvoiceDraft(
            InvoiceId: "TVK2026000000007",
            Ettn: Guid.NewGuid(),
            IssueDate: new DateOnly(2026, 12, 16),
            IssueTime: new TimeOnly(11, 0, 0),
            Profile: InvoiceProfile.TICARIFATURA,
            InvoiceType: InvoiceType.TEVKIFAT,
            CurrencyCode: "TRY",
            Supplier: new PartyInfo("3230512384", "Güvenlik Hiz. A.Ş.", "Şişli", "Cadde", "Şişli", "İstanbul"),
            Customer: new PartyInfo("1234567890", "Fabrika Sanayi A.Ş.", "Dilovası", "OSB", "Dilovası", "Kocaeli"),
            Lines:
            [
                new InvoiceLineRequest(
                    "Tesis Güvenlik Hizmeti",
                    1m,
                    "MON",
                    100000m,
                    20m,
                    Withholding: WithholdingRate.SecurityServices)
            ]);

        CalculatedInvoice calc = InvoiceCalculator.Calculate(draft);

        Assert.Equal(100000.00m, calc.TaxExclusiveAmount);
        Assert.Equal(20000.00m, calc.TotalVatAmount);
        Assert.Equal(18000.00m, calc.TotalWithheldVatAmount);
        Assert.Equal(120000.00m, calc.TaxInclusiveAmount);
        Assert.Equal(102000.00m, calc.PayableAmount);
    }
}
