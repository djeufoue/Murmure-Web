using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class ProductionHostingTests
{
    [Theory]
    [InlineData("Email:Delivery", "Demo")]
    [InlineData("Email:Smtp:Password", "")]
    [InlineData("Email:Smtp:UseSsl", "false")]
    [InlineData("Hosting:PublicOrigin", "http://murmure.example.test")]
    [InlineData("Hosting:PublicOrigin", "https://murmure.example.test/path")]
    [InlineData("Hosting:TrustedProxies:0", "0.0.0.0")]
    [InlineData("Hosting:TrustedProxies:0", "172.30.85.0/24")]
    [InlineData("DataDirectory", "relative-path")]
    public void Configuration_RejectsUnsafeProductionSettings(string key, string value)
    {
        var settings = ValidSettings();
        settings[key] = value;

        Assert.Throws<InvalidOperationException>(() => CreateHosting(settings));
    }

    [Fact]
    public void Configuration_RequiresAnExplicitProxy()
    {
        var settings = ValidSettings();
        settings.Remove("Hosting:TrustedProxies:0");

        Assert.Throws<InvalidOperationException>(() => CreateHosting(settings));
    }

    [Theory]
    [InlineData("https", "murmure.example.test", true)]
    [InlineData("https", "murmure.example.test:443", true)]
    [InlineData("http", "murmure.example.test", false)]
    [InlineData("https", "other.example.test", false)]
    [InlineData("https", "murmure.example.test:8080", false)]
    public void PublicRequest_RequiresConfiguredHostAndHttps(
        string scheme,
        string host,
        bool expected
    )
    {
        var hosting = CreateHosting(ValidSettings());
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Request.Host = new HostString(host);

        Assert.Equal(expected, hosting.IsPublicRequest(context.Request));
    }

    [Theory]
    [InlineData("172.30.85.2", true)]
    [InlineData("::ffff:172.30.85.2", true)]
    [InlineData("172.30.85.3", false)]
    [InlineData("127.0.0.1", false)]
    public async Task Forwarding_TrustsOnlyDeclaredProxy(string remoteAddress, bool trusted)
    {
        var hosting = CreateHosting(ValidSettings());
        var options = new ForwardedHeadersOptions();
        hosting.ConfigureForwarding(options);
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var application = new ApplicationBuilder(services);
        application.UseForwardedHeaders(options);
        application.Run(_ => Task.CompletedTask);
        var pipeline = application.Build();
        var context = new DefaultHttpContext();
        context.RequestServices = services;
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.10";
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        Assert.Equal(trusted, hosting.IsTrustedProxy(context.Connection.RemoteIpAddress));
        await pipeline(context);

        Assert.Equal(trusted ? "https" : "http", context.Request.Scheme);
        Assert.Equal(
            trusted ? "203.0.113.10" : remoteAddress,
            context.Connection.RemoteIpAddress?.ToString()
        );
    }

    private static ProductionHosting CreateHosting(Dictionary<string, string?> settings) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

    private static Dictionary<string, string?> ValidSettings() =>
        new()
        {
            ["Hosting:PublicOrigin"] = "https://murmure.example.test",
            ["Hosting:TrustedProxies:0"] = "172.30.85.2",
            ["Email:Delivery"] = "Smtp",
            ["Email:Smtp:Host"] = "smtp.example.test",
            ["Email:Smtp:Port"] = "587",
            ["Email:Smtp:UseSsl"] = "true",
            ["Email:Smtp:Username"] = "synthetic-user",
            ["Email:Smtp:Password"] = "synthetic-test-only",
            ["Email:Smtp:From"] = "murmure@example.test",
            ["ConnectionStrings:DefaultConnection"] = "synthetic-connection-not-used",
            ["DataDirectory"] = Path.GetTempPath(),
        };
}
