using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class SessionCookieTests
{
    [Theory]
    [InlineData("http", false)]
    [InlineData("https", true)]
    public void SetCookie_ProtectsSessionAndPreservesExpiration(string scheme, bool expectedSecure)
    {
        // Arrange : un contexte HTTP en mémoire, sans serveur ni session réelle.
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        var expiration = new DateTimeOffset(2030, 1, 2, 12, 0, 0, TimeSpan.Zero);

        // Act
        Security.SetCookie(context, "synthetic-session", expiration);

        // Assert
        var cookie = SetCookieHeaderValue.Parse(context.Response.Headers.SetCookie.ToString());
        Assert.Equal(Security.Cookie, cookie.Name.ToString());
        Assert.True(cookie.HttpOnly);
        Assert.Equal(expectedSecure, cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/", cookie.Path.ToString());
        Assert.Equal(expiration, cookie.Expires);
    }
}
