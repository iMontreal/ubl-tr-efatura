using UblTr.Cli;
using UblTr.Engine.Calculation;
using UblTr.Engine.Domain;
using UblTr.Engine.Validation;
using UblTr.Engine.Xml;

return await CliRunner.RunAsync(args);

public static class CliRunner
{
    public static async Task<int> RunAsync(string[] args, TextWriter? stdout = null, TextWriter? stderr = null)
    {
        TextWriter outWriter = stdout ?? Console.Out;
        TextWriter errWriter = stderr ?? Console.Error;

        if (args.Length == 0)
        {
            await outWriter.WriteLineAsync("Kullanım:");
            await outWriter.WriteLineAsync("  ubl-tr sample <cikti.xml>");
            await outWriter.WriteLineAsync("  ubl-tr validate <girdi.xml>");
            await outWriter.WriteLineAsync("  ubl-tr preview <girdi.xml> <cikti.html>");
            return 1;
        }

        string cmd = args[0].ToLowerInvariant();
        switch (cmd)
        {
            case "sample" when args.Length >= 2:
            {
                CalculatedInvoice calc = InvoiceCalculator.Calculate(BuildSampleDraft());
                string xml = UblTrXmlSerializer.SerializeToString(calc);
                await File.WriteAllTextAsync(args[1], xml);
                await outWriter.WriteLineAsync($"Örnek fatura oluşturuldu: {args[1]} (Ödenecek: {calc.PayableAmount:0.00} {calc.Draft.CurrencyCode})");
                return 0;
            }
            case "validate" when args.Length >= 2:
            {
                if (!File.Exists(args[1]))
                {
                    await errWriter.WriteLineAsync($"Dosya bulunamadı: {args[1]}");
                    return 2;
                }

                string xml = await File.ReadAllTextAsync(args[1]);
                ValidationResult result = UblTrValidator.ValidateXml(xml);
                foreach (ValidationIssue issue in result.Issues)
                {
                    await outWriter.WriteLineAsync($"[{issue.Severity}] {issue.Code} ({issue.Field}): {issue.Message}");
                }

                await outWriter.WriteLineAsync(result.IsValid ? "Doğrulama başarılı." : "Doğrulama başarısız.");
                return result.IsValid ? 0 : 2;
            }
            case "preview" when args.Length >= 3:
            {
                if (!File.Exists(args[1]))
                {
                    await errWriter.WriteLineAsync($"Dosya bulunamadı: {args[1]}");
                    return 2;
                }

                string xml = await File.ReadAllTextAsync(args[1]);
                ParsedInvoice parsed = UblTrXmlParser.Parse(xml);
                ValidationResult validation = UblTrValidator.ValidateParsed(parsed);
                if (!validation.IsValid)
                {
                    foreach (ValidationIssue issue in validation.Issues)
                    {
                        await errWriter.WriteLineAsync($"[{issue.Severity}] {issue.Code}: {issue.Message}");
                    }
                    return 2;
                }

                string html = HtmlPreviewRenderer.Render(parsed);
                await File.WriteAllTextAsync(args[2], html);
                await outWriter.WriteLineAsync($"HTML önizleme oluşturuldu: {args[2]}");
                return 0;
            }
            default:
            {
                await errWriter.WriteLineAsync($"Bilinmeyen veya eksik komut: {string.Join(' ', args)}");
                return 1;
            }
        }
    }

    public static InvoiceDraft BuildSampleDraft()
    {
        return new InvoiceDraft(
            InvoiceId: "GIB2026000000001",
            Ettn: Guid.Parse("7f2b4b2a-9a35-48b9-9f76-82b1e10a1122"),
            IssueDate: new DateOnly(2026, 12, 16),
            IssueTime: new TimeOnly(14, 30, 0),
            Profile: InvoiceProfile.TICARIFATURA,
            InvoiceType: InvoiceType.SATIS,
            CurrencyCode: "TRY",
            Supplier: new PartyInfo(
                TaxId: "3230512384",
                Name: "Meridian Yazılım A.Ş.",
                TaxOffice: "Kozyatağı",
                Street: "Atatürk Cad. No:42",
                District: "Kadıköy",
                City: "İstanbul"),
            Customer: new PartyInfo(
                TaxId: "1234567890",
                Name: "Anadolu Makina San. Tic. Ltd. Şti.",
                TaxOffice: "Sincan",
                Street: "OSB 4. Bulvar No:18",
                District: "Sincan",
                City: "Ankara"),
            Lines:
            [
                new InvoiceLineRequest("ERP Lisans Yıllık Bakım", 2m, "C62", 12500.00m, 20m, DiscountRate: 5m, SellerItemCode: "ERP-MNT-01"),
                new InvoiceLineRequest("Teknik Eğitim Hizmeti", 8m, "HUR", 1800.00m, 20m, SellerItemCode: "EDU-08")
            ],
            DocumentDiscountRate: 0m,
            Notes: ["Ödeme vadesi fatura tarihinden itibaren 15 gündür."]);
    }
}
