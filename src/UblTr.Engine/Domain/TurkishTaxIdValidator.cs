namespace UblTr.Engine.Domain;

public enum TaxIdType
{
    Unknown = 0,
    Vkn = 1,
    Tckn = 2
}

public static class TurkishTaxIdValidator
{
    public static TaxIdType Classify(string? taxId)
    {
        if (string.IsNullOrWhiteSpace(taxId))
        {
            return TaxIdType.Unknown;
        }

        string trimmed = taxId.Trim();
        return trimmed.Length switch
        {
            10 when IsValidVkn(trimmed) => TaxIdType.Vkn,
            11 when IsValidTckn(trimmed) => TaxIdType.Tckn,
            _ => TaxIdType.Unknown
        };
    }

    /// <summary>
    /// 10 haneli Vergi Kimlik Numarası (VKN) kontrol basamağını doğrular.
    /// </summary>
    public static bool IsValidVkn(string? vkn)
    {
        if (string.IsNullOrWhiteSpace(vkn))
        {
            return false;
        }

        string s = vkn.Trim();
        if (s.Length != 10)
        {
            return false;
        }

        Span<int> digits = stackalloc int[10];
        for (int i = 0; i < 10; i++)
        {
            char c = s[i];
            if (c < '0' || c > '9')
            {
                return false;
            }
            digits[i] = c - '0';
        }

        int total = 0;
        for (int i = 0; i < 9; i++)
        {
            int tmp = (digits[i] + (9 - i)) % 10;
            if (tmp == 9)
            {
                total += 9;
            }
            else
            {
                int weighted = (tmp * (1 << (9 - i))) % 9;
                total += weighted;
            }
        }

        int checkDigit = (10 - (total % 10)) % 10;
        return digits[9] == checkDigit;
    }

    /// <summary>
    /// 11 haneli T.C. Kimlik Numarası (TCKN) 10. ve 11. hane sağlamasını doğrular.
    /// </summary>
    public static bool IsValidTckn(string? tckn)
    {
        if (string.IsNullOrWhiteSpace(tckn))
        {
            return false;
        }

        string s = tckn.Trim();
        if (s.Length != 11 || s[0] == '0')
        {
            return false;
        }

        Span<int> d = stackalloc int[11];
        for (int i = 0; i < 11; i++)
        {
            char c = s[i];
            if (c < '0' || c > '9')
            {
                return false;
            }
            d[i] = c - '0';
        }

        int oddSum = d[0] + d[2] + d[4] + d[6] + d[8];
        int evenSum = d[1] + d[3] + d[5] + d[7];

        int d10 = (((oddSum * 7) - evenSum) % 10 + 10) % 10;
        if (d[9] != d10)
        {
            return false;
        }

        int firstTenSum = 0;
        for (int i = 0; i < 10; i++)
        {
            firstTenSum += d[i];
        }

        int d11 = firstTenSum % 10;
        return d[10] == d11;
    }
}
