using System.Globalization;
using System.Text;

namespace KeyGuard.App.ViewModels;

/// <summary>Reads a past date or time typed in a short form, such as 1231 or 1730.</summary>
internal static class MomentInput
{
    private static readonly char[] TimeSeparators = [':', '.', ' ', 'h'];
    private static readonly char[] DateSeparators = ['/', '-', '.', ' '];

    /// <summary>Reads 17:30, 17.30, 1730, 930 or 9 (on the hour).</summary>
    public static bool TryReadTime(string text, out TimeOnly time)
    {
        time = default;
        text = Clean(text);
        string[] parts = text.Split(TimeSeparators, StringSplitOptions.RemoveEmptyEntries);
        (string hours, string minutes) = parts switch
        {
            [{ Length: 1 or 2 } hour, { Length: 2 } minute] => (hour, minute),
            [{ Length: 3 or 4 } both] => (both[..^2], both[^2..]),
            [{ Length: 1 or 2 } hour] => (hour, "00"),
            _ => ("", "")
        };
        if (!TryNumber(hours, out int h) || !TryNumber(minutes, out int m) || h > 23 || m > 59)
        {
            return false;
        }

        time = new TimeOnly(h, m);
        return true;
    }

    /// <summary>Reads digits or separated numbers in the order of the culture. Without a year, the latest such day up to today is used.</summary>
    public static bool TryReadDate(string text, DateTime today, CultureInfo culture, out DateTime date)
    {
        date = default;
        text = Clean(text);
        bool dayFirst = IsDayFirst(culture);
        if (TryNumber(text, out _))
        {
            return text.Length switch
            {
                // 131 could be January 31 or 1 March when the day comes first.
                3 when !dayFirst => TryWithoutYear(text[..1], text[1..], today, out date),
                4 when dayFirst => TryWithoutYear(text[2..], text[..2], today, out date),
                4 => TryWithoutYear(text[..2], text[2..], today, out date),
                8 => TryCompact(text, "yyyyMMdd", out date) || TryCompact(text, dayFirst ? "ddMMyyyy" : "MMddyyyy", out date),
                _ => false
            };
        }

        string[] parts = text.Split(DateSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && parts.All(part => part.Length <= 2))
        {
            return dayFirst
                ? TryWithoutYear(parts[1], parts[0], today, out date)
                : TryWithoutYear(parts[0], parts[1], today, out date);
        }

        return (parts.Length > 2 || text.Any(char.IsLetter)) &&
            DateTime.TryParse(text, culture, DateTimeStyles.None, out date) && IsPlausible(ref date);
    }

    public static bool IsDayFirst(CultureInfo culture)
    {
        string pattern = culture.DateTimeFormat.ShortDatePattern;
        return pattern.IndexOf('d') < pattern.IndexOf('M');
    }

    private static bool TryWithoutYear(string monthText, string dayText, DateTime today, out DateTime date)
    {
        date = default;
        if (!TryNumber(monthText, out int month) || !TryNumber(dayText, out int day) || month is < 1 or > 12 || day < 1)
        {
            return false;
        }

        // Feb 29 can be up to eight years back.
        for (int year = today.Year; year >= today.Year - 8; year--)
        {
            if (day <= DateTime.DaysInMonth(year, month) && new DateTime(year, month, day) is var candidate && candidate <= today.Date)
            {
                date = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool TryCompact(string text, string format, out DateTime date) =>
        DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) && IsPlausible(ref date);

    private static bool IsPlausible(ref DateTime date)
    {
        date = date.Date;
        return date.Year is >= 2000 and < 2100;
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    // A Japanese keyboard can type full-width digits and colons.
    private static string Clean(string text) => text.Normalize(NormalizationForm.FormKC).Trim();
}
