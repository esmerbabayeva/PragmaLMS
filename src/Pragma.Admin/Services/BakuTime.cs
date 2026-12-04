using Pragma.Application.Common;

namespace Pragma.Admin.Services;

public static class BakuTime
{
    public static DateTime ToBaku(this DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(AsUtc(utc), FinalDeadlineHelper.BakuTimeZone);

    public static string ToBakuString(this DateTime utc, string format) => utc.ToBaku().ToString(format);

    public static string? ToBakuString(this DateTime? utc, string format) => utc?.ToBakuString(format);

    public static DateTime StartOfBakuDayUtc(DateTime bakuDate) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(bakuDate.Date, DateTimeKind.Unspecified), FinalDeadlineHelper.BakuTimeZone);

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
