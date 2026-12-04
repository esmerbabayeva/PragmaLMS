namespace Pragma.Application.Common;

public static class UtcTime
{
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    public static long ToUnixSeconds(DateTime value) =>
        new DateTimeOffset(AsUtc(value)).ToUnixTimeSeconds();
}
