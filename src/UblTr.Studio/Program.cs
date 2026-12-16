using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using UblTr.Cli;
using UblTr.Engine.Calculation;
using UblTr.Engine.Domain;
using UblTr.Engine.Validation;
using UblTr.Engine.Xml;

var app = UblStudioHost.BuildApp(args);
bool noBrowser = args.Any(a => string.Equals(a, "--no-browser", StringComparison.OrdinalIgnoreCase));

if (!noBrowser)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        string url = app.Urls.FirstOrDefault() ?? UblStudioHost.DefaultUrl;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Headless veya varsayılan tarayıcı yoksa sessiz geç.
        }
    });
}

app.Run();

public static class UblStudioHost
{
    public const string DefaultUrl = "http://127.0.0.1:5142";

    public static WebApplication BuildApp(string[] args, string? listenUrl = null)
    {
        var options = new WebApplicationOptions
        {
            Args = args.Where(a => !string.Equals(a, "--no-browser", StringComparison.OrdinalIgnoreCase)).ToArray(),
            ContentRootPath = AppContext.BaseDirectory
        };

        var builder = WebApplication.CreateBuilder(options);
        builder.WebHost.UseUrls(listenUrl ?? DefaultUrl);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = null;
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

        var app = builder.Build();
        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        app.MapGet("/api/presets/{key}", (string key) =>
        {
            InvoiceDraft draft = key.ToLowerInvariant() switch
            {
                "tevkifat" => new InvoiceDraft(
                    InvoiceId: "TVK2026000000012",
                    Ettn: Guid.NewGuid(),
                    IssueDate: DateOnly.FromDateTime(DateTime.Today),
                    IssueTime: new TimeOnly(14, 15, 0),
                    Profile: InvoiceProfile.TICARIFATURA,
                    InvoiceType: InvoiceType.TEVKIFAT,
                    CurrencyCode: "TRY",
                    Supplier: new PartyInfo("3230512384", "Anadolu Güvenlik Hizmetleri A.Ş.", "Şişli", "Büyükdere Cad. No:110", "Şişli", "İstanbul"),
                    Customer: new PartyInfo("1234567890", "Marmara Lojistik San. Tic. A.Ş.", "Dilovası", "İMES OSB 3. Sokak", "Dilovası", "Kocaeli"),
                    Lines:
                    [
                        new InvoiceLineRequest("Tesis Özel Güvenlik Hizmeti (9/10 Tevkifat)", 1m, "MON", 85000m, 20m, SellerItemCode: "SRV-607", Withholding: WithholdingRate.SecurityServices),
                        new InvoiceLineRequest("Devriye ve Kontrol Sistemi", 2m, "C62", 4500m, 20m, SellerItemCode: "SRV-607B", Withholding: WithholdingRate.SecurityServices)
                    ],
                    DocumentDiscountRate: 0m,
                    Notes: ["607 kodlu Özel Güvenlik Hizmeti kapsamında 9/10 KDV tevkifatı uygulanmıştır."]),

                "istisna" => new InvoiceDraft(
                    InvoiceId: "IST2026000000008",
                    Ettn: Guid.NewGuid(),
                    IssueDate: DateOnly.FromDateTime(DateTime.Today),
                    IssueTime: new TimeOnly(11, 0, 0),
                    Profile: InvoiceProfile.IHRACAT,
                    InvoiceType: InvoiceType.ISTISNA,
                    CurrencyCode: "EUR",
                    Supplier: new PartyInfo("3230512384", "Ege Makina İhracat A.Ş.", "Konak", "Kemalpaşa Cad. No:24", "Bornova", "İzmir"),
                    Customer: new PartyInfo("9999999994", "Nordic Industrial GmbH", "Hamburg-Mitte", "Hafenstrasse 18", "Mitte", "Hamburg", "Germany", "DE"),
                    Lines:
                    [
                        new InvoiceLineRequest("CNC Torna Yedek Mil", 15m, "C62", 420m, 0m, DiscountRate: 5m, SellerItemCode: "EXP-301", ExemptionReasonCode: "301", ExemptionReason: "11/1-a Mal İhracatı")
                    ],
                    DocumentDiscountRate: 0m,
                    Notes: ["301 Mal İhracatı kapsamında KDV hesaplanmamıştır."]),

                _ => CliRunner.BuildSampleDraft()
            };

            return Results.Ok(ToDto(draft));
        });

        app.MapGet("/api/check-tax-id/{taxId}", (string taxId) =>
        {
            TaxIdType kind = TurkishTaxIdValidator.Classify(taxId);
            return Results.Ok(new
            {
                TaxId = taxId.Trim(),
                Valid = kind != TaxIdType.Unknown,
                Type = kind.ToString()
            });
        });

        app.MapPost("/api/generate", (GenerateInvoiceRequest req) =>
        {
            try
            {
                if (!DateOnly.TryParse(req.IssueDate, out DateOnly issueDate))
                {
                    issueDate = DateOnly.FromDateTime(DateTime.Today);
                }
                if (!TimeOnly.TryParse(req.IssueTime, out TimeOnly issueTime))
                {
                    issueTime = new TimeOnly(12, 0, 0);
                }

                Guid ettn = Guid.TryParse(req.Ettn, out Guid g) && g != Guid.Empty ? g : Guid.NewGuid();
                var lines = req.Lines.Select(l => new InvoiceLineRequest(
                    l.ItemName,
                    l.Quantity,
                    string.IsNullOrWhiteSpace(l.UnitCode) ? "C62" : l.UnitCode,
                    l.UnitPrice,
                    l.VatRate,
                    l.DiscountRate,
                    l.SellerItemCode,
                    l.ExemptionReasonCode,
                    l.ExemptionReason,
                    ResolveWithholding(l.WithholdingCode))).ToList();

                var draft = new InvoiceDraft(
                    req.InvoiceId,
                    ettn,
                    issueDate,
                    issueTime,
                    req.Profile,
                    req.InvoiceType,
                    string.IsNullOrWhiteSpace(req.CurrencyCode) ? "TRY" : req.CurrencyCode.ToUpperInvariant(),
                    req.Supplier,
                    req.Customer,
                    lines,
                    req.DocumentDiscountRate,
                    string.IsNullOrWhiteSpace(req.Note) ? null : [req.Note]);

                CalculatedInvoice calc = InvoiceCalculator.Calculate(draft);
                string xml = UblTrXmlSerializer.SerializeToString(calc);
                ParsedInvoice parsed = UblTrXmlParser.Parse(xml);
                ValidationResult validation = UblTrValidator.ValidateParsed(parsed);
                string html = HtmlPreviewRenderer.Render(parsed);

                return Results.Ok(new
                {
                    Calculated = new
                    {
                        calc.LineExtensionAmount,
                        calc.AllowanceTotalAmount,
                        calc.TaxExclusiveAmount,
                        calc.TotalVatAmount,
                        calc.TotalWithheldVatAmount,
                        calc.TaxInclusiveAmount,
                        calc.PayableAmount,
                        calc.VatBreakdowns,
                        calc.WithholdingBreakdowns
                    },
                    Xml = xml,
                    Html = html,
                    Validation = validation
                });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/validate-xml", (ValidateXmlRequest req) =>
        {
            ValidationResult result = UblTrValidator.ValidateXml(req.Xml);
            string? previewHtml = null;
            ParsedInvoice? parsed = null;
            try
            {
                parsed = UblTrXmlParser.Parse(req.Xml);
                previewHtml = HtmlPreviewRenderer.Render(parsed);
            }
            catch
            {
                // Parse hatası zaten ValidationResult içinde döner.
            }

            return Results.Ok(new
            {
                Validation = result,
                Html = previewHtml,
                Summary = parsed is null ? null : new
                {
                    parsed.InvoiceId,
                    parsed.Uuid,
                    parsed.ProfileId,
                    parsed.InvoiceTypeCode,
                    parsed.CurrencyCode,
                    parsed.TaxExclusiveAmount,
                    parsed.TotalVatAmount,
                    parsed.TotalWithheldVatAmount,
                    parsed.PayableAmount
                }
            });
        });

        app.MapPost("/api/download-xml", (ValidateXmlRequest req) =>
        {
            byte[] bytes = Encoding.UTF8.GetBytes(req.Xml ?? string.Empty);
            return Results.File(bytes, "application/xml", "efatura.xml");
        });

        return app;
    }

    private static WithholdingRate? ResolveWithholding(string? code) => code switch
    {
        "601" => WithholdingRate.ConstructionWorks,
        "602" => WithholdingRate.ConsultingAuditing,
        "604" => WithholdingRate.CleaningServices,
        "607" => WithholdingRate.SecurityServices,
        "624" => WithholdingRate.FreightTransport,
        "625" => WithholdingRate.CommercialAdvertising,
        "627" => WithholdingRate.IronSteelProducts,
        _ => null
    };

    private static object ToDto(InvoiceDraft d) => new
    {
        d.InvoiceId,
        Ettn = d.Ettn.ToString("D"),
        IssueDate = d.IssueDate.ToString("yyyy-MM-dd"),
        IssueTime = d.IssueTime.ToString("HH:mm:ss"),
        Profile = d.Profile.ToString(),
        InvoiceType = d.InvoiceType.ToString(),
        d.CurrencyCode,
        d.DocumentDiscountRate,
        Note = d.Notes?.FirstOrDefault() ?? "",
        d.Supplier,
        d.Customer,
        Lines = d.Lines.Select(l => new
        {
            l.ItemName,
            l.Quantity,
            l.UnitCode,
            l.UnitPrice,
            l.VatRate,
            l.DiscountRate,
            l.SellerItemCode,
            l.ExemptionReasonCode,
            l.ExemptionReason,
            WithholdingCode = l.Withholding?.Code ?? ""
        })
    };

    public sealed record LineDto(
        string ItemName,
        decimal Quantity,
        string UnitCode,
        decimal UnitPrice,
        decimal VatRate,
        decimal DiscountRate,
        string? SellerItemCode,
        string? ExemptionReasonCode,
        string? ExemptionReason,
        string? WithholdingCode);

    public sealed record GenerateInvoiceRequest(
        string InvoiceId,
        string? Ettn,
        string? IssueDate,
        string? IssueTime,
        InvoiceProfile Profile,
        InvoiceType InvoiceType,
        string CurrencyCode,
        PartyInfo Supplier,
        PartyInfo Customer,
        List<LineDto> Lines,
        decimal DocumentDiscountRate,
        string? Note);

    public sealed record ValidateXmlRequest(string Xml);
}
