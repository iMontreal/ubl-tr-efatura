using System.Globalization;
using System.Net;
using System.Text;
using UblTr.Engine.Xml;

namespace UblTr.Cli;

public static class HtmlPreviewRenderer
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    public static string Render(ParsedInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        string E(string? s) => WebUtility.HtmlEncode(s ?? "-");
        string Money(decimal? v) => (v ?? 0m).ToString("N2", TrCulture) + " " + E(invoice.CurrencyCode ?? "TRY");

        var rows = new StringBuilder();
        foreach (ParsedLine line in invoice.Lines)
        {
            rows.AppendLine($"""
                <tr>
                  <td>{E(line.LineId)}</td>
                  <td>{E(line.ItemName)}</td>
                  <td class="num">{line.Quantity.ToString("N2", TrCulture)} {E(line.UnitCode)}</td>
                  <td class="num">{line.UnitPrice.ToString("N2", TrCulture)}</td>
                  <td class="num">%{line.VatRate.ToString("0.##", TrCulture)}</td>
                  <td class="num">{line.VatAmount.ToString("N2", TrCulture)}</td>
                  <td class="num">{line.LineExtensionAmount.ToString("N2", TrCulture)}</td>
                </tr>
                """);
        }

        string withholdingRow = invoice.TotalWithheldVatAmount is > 0m
            ? $"<tr><th>Hesaplanan KDV Tevkifatı</th><td class=\"num\">-{Money(invoice.TotalWithheldVatAmount)}</td></tr>"
            : string.Empty;

        return $$"""
<!DOCTYPE html>
<html lang="tr">
<head>
  <meta charset="utf-8" />
  <title>e-Fatura {{E(invoice.InvoiceId)}}</title>
  <style>
    body { font-family: "Segoe UI", Arial, sans-serif; color: #1f2937; margin: 32px; font-size: 13px; }
    .box { max-width: 920px; margin: 0 auto; border: 1px solid #cbd5e1; padding: 24px; }
    .head { display: flex; justify-content: space-between; border-bottom: 2px solid #0f172a; padding-bottom: 12px; margin-bottom: 16px; }
    .parties { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 20px; }
    .card { border: 1px solid #e2e8f0; padding: 12px; background: #f8fafc; }
    table { width: 100%; border-collapse: collapse; margin-top: 12px; }
    th, td { border: 1px solid #cbd5e1; padding: 8px; text-align: left; }
    th { background: #f1f5f9; }
    .num { text-align: right; font-variant-numeric: tabular-nums; }
    .totals { width: 360px; margin-left: auto; margin-top: 16px; }
  </style>
</head>
<body>
  <div class="box">
    <div class="head">
      <div>
        <h2 style="margin:0;">UBL-TR {{E(invoice.ProfileId)}} ({{E(invoice.InvoiceTypeCode)}})</h2>
        <div>ETTN: {{E(invoice.Uuid)}}</div>
      </div>
      <div style="text-align:right;">
        <div><strong>Fatura No:</strong> {{E(invoice.InvoiceId)}}</div>
        <div><strong>Tarih:</strong> {{E(invoice.IssueDate)}}</div>
      </div>
    </div>

    <div class="parties">
      <div class="card">
        <strong>Düzenleyen (Satıcı)</strong><br />
        {{E(invoice.Supplier?.Name)}}<br />
        {{E(invoice.Supplier?.SchemeId)}}: {{E(invoice.Supplier?.TaxId)}}<br />
        Vergi Dairesi: {{E(invoice.Supplier?.TaxOffice)}}<br />
        {{E(invoice.Supplier?.District)}} / {{E(invoice.Supplier?.City)}}
      </div>
      <div class="card">
        <strong>Alıcı (Müşteri)</strong><br />
        {{E(invoice.Customer?.Name)}}<br />
        {{E(invoice.Customer?.SchemeId)}}: {{E(invoice.Customer?.TaxId)}}<br />
        Vergi Dairesi: {{E(invoice.Customer?.TaxOffice)}}<br />
        {{E(invoice.Customer?.District)}} / {{E(invoice.Customer?.City)}}
      </div>
    </div>

    <table>
      <thead>
        <tr>
          <th>#</th>
          <th>Mal / Hizmet</th>
          <th class="num">Miktar</th>
          <th class="num">Birim Fiyat</th>
          <th class="num">KDV %</th>
          <th class="num">KDV Tutarı</th>
          <th class="num">Mal Hizmet Tutarı</th>
        </tr>
      </thead>
      <tbody>
        {{rows}}
      </tbody>
    </table>

    <table class="totals">
      <tr><th>Mal Hizmet Toplam</th><td class="num">{{Money(invoice.LineExtensionAmount)}}</td></tr>
      <tr><th>Toplam İskonto</th><td class="num">{{Money(invoice.AllowanceTotalAmount)}}</td></tr>
      <tr><th>KDV Matrahı</th><td class="num">{{Money(invoice.TaxExclusiveAmount)}}</td></tr>
      <tr><th>Hesaplanan KDV</th><td class="num">{{Money(invoice.TotalVatAmount)}}</td></tr>
      {{withholdingRow}}
      <tr><th>Vergiler Dahil Toplam</th><td class="num">{{Money(invoice.TaxInclusiveAmount)}}</td></tr>
      <tr><th><strong>Ödenecek Tutar</strong></th><td class="num"><strong>{{Money(invoice.PayableAmount)}}</strong></td></tr>
    </table>
  </div>
</body>
</html>
""";
    }
}
