using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

public static class Security
{
    public const string Cookie = "murmure.session";
    public static DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public const long SessionLifetimeSeconds = 60L * 24 * 3600;

    public static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string GetCurrentUserId(HttpContext httpContext) =>
        (string)httpContext.Items["userId"]!;

    public static string GetCurrentSessionId(HttpContext httpContext) =>
        (string)httpContext.Items["sessionId"]!;

    public static bool IsArmoredPayload(string value, string kind, int maximumLength) =>
        value.Length <= maximumLength
        && value.StartsWith("-----BEGIN PGP " + kind + "-----", StringComparison.Ordinal)
        && value.Contains("-----END PGP " + kind + "-----", StringComparison.Ordinal);

    public static void SetCookie(HttpContext httpContext, string token, DateTimeOffset expires) =>
        httpContext.Response.Cookies.Append(
            Cookie,
            token,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = httpContext.Request.IsHttps,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                Expires = expires,
                IsEssential = true,
            }
        );
}
