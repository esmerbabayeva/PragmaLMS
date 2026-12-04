namespace Pragma.Admin.Services;

public static class RefreshTokenCookie
{
    public const string Name = "pragma_rt";

    public static string? Read(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var headers))
            return null;

        foreach (var header in headers)
        {
            var pair = header.Split(';', 2)[0].Trim();
            var separator = pair.IndexOf('=');
            if (separator <= 0 || !string.Equals(pair[..separator], Name, StringComparison.Ordinal))
                continue;

            var value = Uri.UnescapeDataString(pair[(separator + 1)..]);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        return null;
    }
}
