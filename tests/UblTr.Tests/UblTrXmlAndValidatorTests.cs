using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using UblTr.Cli;
using UblTr.Engine.Calculation;
using UblTr.Engine.Domain;
using UblTr.Engine.Validation;
using UblTr.Engine.Xml;

namespace UblTr.Tests;

public class UblTrXmlAndValidatorTests
{
    [Fact]
    public void SerializeParseValidate_RoundTripsValidWithholdingInvoice()
    {
        var draft = new InvoiceDraft(
            InvoiceId: "MRD2026000000019",
            Ettn: Guid.NewGuid(),
            IssueDate: new DateOnly(2026, 12, 16),
            IssueTime: new TimeOnly(16, 45, 0),
            Profile: InvoiceProfile.TICARIFATURA,
            InvoiceType: InvoiceType.TEVKIFAT,
            CurrencyCode: "TRY",
            Supplier: new PartyInfo("3230512384", "Lojistik A.Ş.", "Kartal", "E-5 Yan Yol", "Kartal", "İstanbul"),
            Customer: new PartyInfo("9999999994", "Üretim Ltd. Şti.", "Gebze", "GOSB", "Gebze", "Kocaeli"),
            Lines:
            [
                new InvoiceLineRequest("Şehirlerarası Yük Taşıma", 4m, "C62", 5000m, 20m, DiscountRate: 10m, Withholding: WithholdingRate.FreightTransport)
            ]);

        CalculatedInvoice calc = InvoiceCalculator.Calculate(draft);
        string xml = UblTrXmlSerializer.SerializeToString(calc);

        ParsedInvoice parsed = UblTrXmlParser.Parse(xml);
        ValidationResult validation = UblTrValidator.ValidateParsed(parsed);

        Assert.True(validation.IsValid);
        Assert.Empty(validation.Issues);
        Assert.Equal(draft.InvoiceId, parsed.InvoiceId);
        Assert.Equal(calc.PayableAmount, parsed.PayableAmount);
        Assert.Equal(calc.TotalWithheldVatAmount, parsed.TotalWithheldVatAmount);
        Assert.Single(parsed.Lines);
    }

    [Fact]
    public void Validator_RejectsIstisnaWithoutExemptionReason_AndTamperedTotals()
    {
        var draft = new InvoiceDraft(
            InvoiceId: "IST2026000000003",
            Ettn: Guid.NewGuid(),
            IssueDate: new DateOnly(2026, 12, 16),
            IssueTime: new TimeOnly(9, 0, 0),
            Profile: InvoiceProfile.IHRACAT,
            InvoiceType: InvoiceType.ISTISNA,
            CurrencyCode: "USD",
            Supplier: new PartyInfo("3230512384", "İhracatçı A.Ş.", "Beşiktaş", "Barbaros", "Beşiktaş", "İstanbul"),
            Customer: new PartyInfo("1234567890", "Yurt Dışı Alıcı", null, "Main St", "Center", "Berlin", "Germany", "DE"),
            Lines:
            [
                new InvoiceLineRequest("Makine Parçası", 10m, "C62", 250m, 0m)
            ]);

        CalculatedInvoice calc = InvoiceCalculator.Calculate(draft);
        XDocument doc = UblTrXmlSerializer.Serialize(calc);

        // Tutarı boz
        XElement legal = doc.Root!.Element(UblNamespaces.Cac + "LegalMonetaryTotal")!;
        legal.Element(UblNamespaces.Cbc + "PayableAmount")!.Value = "9999.00";

        ValidationResult result = UblTrValidator.ValidateXml(doc.ToString());

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "ISTISNA_REASON");
        Assert.Contains(result.Issues, i => i.Code == "PAYABLE_MISMATCH");
    }

    [Fact]
    public async Task CliRunner_GeneratesValidatesAndRendersHtmlPreview()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ubl_cli_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string xmlPath = Path.Combine(tempDir, "fatura.xml");
        string htmlPath = Path.Combine(tempDir, "fatura.html");

        try
        {
            using var outWriter = new StringWriter();
            using var errWriter = new StringWriter();

            int sampleExit = await CliRunner.RunAsync(["sample", xmlPath], outWriter, errWriter);
            int validateExit = await CliRunner.RunAsync(["validate", xmlPath], outWriter, errWriter);
            int previewExit = await CliRunner.RunAsync(["preview", xmlPath, htmlPath], outWriter, errWriter);

            Assert.Equal(0, sampleExit);
            Assert.Equal(0, validateExit);
            Assert.Equal(0, previewExit);
            Assert.True(File.Exists(htmlPath));

            string html = await File.ReadAllTextAsync(htmlPath);
            Assert.Contains("GIB2026000000001", html);
            Assert.Contains("Meridian Yazılım A.Ş.", html);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task StudioHost_ServesUiAndGeneratesTevkifatInvoiceViaHttp()
    {
        var app = UblStudioHost.BuildApp([], "http://127.0.0.1:0");
        await app.StartAsync();
        try
        {
            string baseUrl = app.Urls.Single();
            using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

            string indexHtml = await http.GetStringAsync("/");
            Assert.Contains("UBL-TR 1.2 e-Fatura", indexHtml);

            JsonElement preset = await http.GetFromJsonAsync<JsonElement>("/api/presets/tevkifat");
            using HttpResponseMessage genResp = await http.PostAsJsonAsync("/api/generate", preset);
            genResp.EnsureSuccessStatusCode();

            JsonElement generated = await genResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(generated.GetProperty("Validation").GetProperty("IsValid").GetBoolean());
            Assert.True(generated.GetProperty("Calculated").GetProperty("TotalWithheldVatAmount").GetDecimal() > 0m);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
