namespace Pragma.Application.Common;

public static class CardNumber
{
    public static string Normalize(string? number) =>
        new((number ?? string.Empty).Where(char.IsDigit).ToArray());

    public static bool PassesLuhn(string digits)
    {
        if (digits.Length is < 12 or > 19) return false;

        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i] - '0';
            if (doubleIt)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }
            sum += d;
            doubleIt = !doubleIt;
        }
        return sum % 10 == 0;
    }

    public static string DetectBrand(string digits)
    {
        if (digits.StartsWith('4')) return "Visa";
        if (digits.Length >= 2 && digits[0] == '5' && digits[1] is >= '1' and <= '5') return "Mastercard";
        if (digits.Length >= 4 && int.TryParse(digits[..4], out var prefix) && prefix is >= 2221 and <= 2720) return "Mastercard";
        return "Card";
    }

    public static string Last4(string digits) => digits.Length >= 4 ? digits[^4..] : digits;
}
