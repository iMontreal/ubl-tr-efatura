using UblTr.Engine.Domain;

namespace UblTr.Engine.Calculation;

public static class InvoiceCalculator
{
    private const MidpointRounding KurusRounding = MidpointRounding.AwayFromZero;

    public static decimal Round2(decimal value) => Math.Round(value, 2, KurusRounding);

    public static CalculatedInvoice Calculate(InvoiceDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Lines.Count == 0)
        {
            throw new ArgumentException("Faturada en az bir kalem olmalıdır.", nameof(draft));
        }

        if (draft.DocumentDiscountRate < 0m || draft.DocumentDiscountRate >= 100m)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "Belge geneli iskonto oranı 0 ile 100 arasında olmalıdır.");
        }

        var working = new List<WorkingLine>(draft.Lines.Count);
        decimal lineExtensionSum = 0m;

        for (int i = 0; i < draft.Lines.Count; i++)
        {
            InvoiceLineRequest req = draft.Lines[i];
            if (req.Quantity <= 0m)
            {
                throw new ArgumentException($"Kalem {i + 1} miktarı 0'dan büyük olmalıdır.", nameof(draft));
            }
            if (req.UnitPrice < 0m)
            {
                throw new ArgumentException($"Kalem {i + 1} birim fiyatı negatif olamaz.", nameof(draft));
            }
            if (req.DiscountRate < 0m || req.DiscountRate > 100m)
            {
                throw new ArgumentException($"Kalem {i + 1} iskonto oranı 0-100 aralığında olmalıdır.", nameof(draft));
            }
            if (req.VatRate < 0m || req.VatRate > 100m)
            {
                throw new ArgumentException($"Kalem {i + 1} KDV oranı 0-100 aralığında olmalıdır.", nameof(draft));
            }

            decimal gross = Round2(req.Quantity * req.UnitPrice);
            decimal lineDiscount = req.DiscountRate > 0m ? Round2(gross * req.DiscountRate / 100m) : 0m;
            decimal netLine = gross - lineDiscount;

            lineExtensionSum += netLine;
            working.Add(new WorkingLine(i + 1, req, gross, lineDiscount, netLine));
        }

        decimal allowanceTotal = draft.DocumentDiscountRate > 0m
            ? Round2(lineExtensionSum * draft.DocumentDiscountRate / 100m)
            : 0m;

        decimal taxExclusive = lineExtensionSum - allowanceTotal;

        // Belge altı iskonto varsa kuruş artığını en büyük net tutarlı kaleme vererek toplam tutarlılığını koru.
        if (allowanceTotal > 0m && lineExtensionSum > 0m)
        {
            decimal allocatedSum = 0m;
            int largestIdx = 0;
            for (int i = 0; i < working.Count; i++)
            {
                if (working[i].NetLineAmount > working[largestIdx].NetLineAmount)
                {
                    largestIdx = i;
                }

                decimal share = Round2(allowanceTotal * working[i].NetLineAmount / lineExtensionSum);
                working[i].DocumentDiscountAllocated = share;
                allocatedSum += share;
            }

            decimal diff = allowanceTotal - allocatedSum;
            if (diff != 0m)
            {
                working[largestIdx].DocumentDiscountAllocated += diff;
            }
        }

        var calculatedLines = new List<CalculatedLine>(working.Count);
        foreach (WorkingLine w in working)
        {
            decimal taxable = w.NetLineAmount - w.DocumentDiscountAllocated;
            decimal vat = Round2(taxable * w.Request.VatRate / 100m);
            decimal withheld = 0m;
            if (w.Request.Withholding is not null && vat > 0m)
            {
                withheld = Round2(vat * w.Request.Withholding.Numerator / w.Request.Withholding.Denominator);
            }

            calculatedLines.Add(new CalculatedLine(
                w.LineNumber,
                w.Request.ItemName,
                w.Request.SellerItemCode,
                w.Request.Quantity,
                w.Request.UnitCode,
                w.Request.UnitPrice,
                w.GrossAmount,
                w.Request.DiscountRate,
                w.DiscountAmount,
                w.NetLineAmount,
                w.DocumentDiscountAllocated,
                taxable,
                w.Request.VatRate,
                vat,
                w.Request.ExemptionReasonCode,
                w.Request.ExemptionReason,
                w.Request.Withholding,
                withheld));
        }

        // KDV dağılımı (oran + istisna kodu bazında matrah toplamı)
        var vatBreakdowns = calculatedLines
            .GroupBy(l => (l.VatRate, Code: l.ExemptionReasonCode ?? string.Empty, Reason: l.ExemptionReason ?? string.Empty))
            .OrderBy(g => g.Key.VatRate)
            .Select(g =>
            {
                decimal groupTaxable = g.Sum(x => x.TaxableAmount);
                decimal groupVat = Round2(groupTaxable * g.Key.VatRate / 100m);
                return new VatBreakdown(
                    g.Key.VatRate,
                    groupTaxable,
                    groupVat,
                    string.IsNullOrEmpty(g.Key.Code) ? null : g.Key.Code,
                    string.IsNullOrEmpty(g.Key.Reason) ? null : g.Key.Reason);
            })
            .ToList();

        // KDV dağılımı kuruş toplamını satır KDV toplamlarıyla uyumlu tut
        decimal totalVat = vatBreakdowns.Sum(v => v.VatAmount);

        var withholdingBreakdowns = calculatedLines
            .Where(l => l.Withholding is not null && l.VatAmount > 0m)
            .GroupBy(l => l.Withholding!.Code)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                WithholdingRate wh = g.First().Withholding!;
                decimal baseVat = g.Sum(x => x.VatAmount);
                decimal withheld = Round2(baseVat * wh.Numerator / wh.Denominator);
                return new WithholdingBreakdown(wh.Code, wh.Description, wh.Percent, baseVat, withheld);
            })
            .ToList();

        decimal totalWithheld = withholdingBreakdowns.Sum(w => w.WithheldAmount);
        decimal taxInclusive = taxExclusive + totalVat;
        decimal payable = taxInclusive - totalWithheld;

        return new CalculatedInvoice(
            draft,
            calculatedLines,
            vatBreakdowns,
            withholdingBreakdowns,
            lineExtensionSum,
            allowanceTotal,
            taxExclusive,
            totalVat,
            totalWithheld,
            taxInclusive,
            payable);
    }

    private sealed class WorkingLine(
        int lineNumber,
        InvoiceLineRequest request,
        decimal grossAmount,
        decimal discountAmount,
        decimal netLineAmount)
    {
        public int LineNumber { get; } = lineNumber;
        public InvoiceLineRequest Request { get; } = request;
        public decimal GrossAmount { get; } = grossAmount;
        public decimal DiscountAmount { get; } = discountAmount;
        public decimal NetLineAmount { get; } = netLineAmount;
        public decimal DocumentDiscountAllocated { get; set; }
    }
}
