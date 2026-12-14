using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Murmure.Api.Services;

public sealed class ProductionHosting
{
    public Uri PublicOrigin { get; }
    public IReadOnlyList<IPAddress> TrustedProxies { get; }

    public ProductionHosting(IConfiguration configuration)
    {
        if (
            !Uri.TryCreate(configuration["Hosting:PublicOrigin"], UriKind.Absolute, out var origin)
            || origin.Scheme != "https"
            || !origin.IsDefaultPort
            || origin.AbsolutePath != "/"
            || origin.Query.Length > 0
            || origin.Fragment.Length > 0
            || origin.UserInfo.Length > 0
        )
        {
            throw new InvalidOperationException(
                "Hosting:PublicOrigin doit être une origine HTTPS sans chemin."
            );
        }

        PublicOrigin = origin;
        var proxyValues = configuration.GetSection("Hosting:TrustedProxies").Get<string[]>() ?? [];
        var proxies = new List<IPAddress>();

        foreach (var value in proxyValues)
        {
            if (
                !IPAddress.TryParse(value, out var address)
                || address.Equals(IPAddress.Any)
                || address.Equals(IPAddress.IPv6Any)
            )
            {
                throw new InvalidOperationException(
                    "Chaque proxy de confiance doit être une adresse IP précise."
                );
            }

            proxies.Add(address);
        }

        if (proxies.Count == 0)
        {
            throw new InvalidOperationException(
                "Au moins un proxy de confiance est requis en production."
            );
        }

        TrustedProxies = proxies;

        if (configuration["Email:Delivery"] != "Smtp")
        {
            throw new InvalidOperationException("Le mode SMTP est obligatoire en production.");
        }

        VerificationEmail.ValidateSmtpConfiguration(configuration);

        if (
            string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"))
            || !Path.IsPathFullyQualified(configuration["DataDirectory"] ?? "")
        )
        {
            throw new InvalidOperationException(
                "Connexion SQL et dossier de données absolu requis en production."
            );
        }
    }

    public bool IsTrustedProxy(IPAddress? address) =>
        address is not null
        && TrustedProxies.Any(proxy => proxy.MapToIPv6().Equals(address.MapToIPv6()));

    public bool IsPublicRequest(HttpRequest request) =>
        request.IsHttps
        && string.Equals(request.Host.Host, PublicOrigin.Host, StringComparison.OrdinalIgnoreCase)
        && (request.Host.Port is null or 443);

    public void ConfigureForwarding(ForwardedHeadersOptions options)
    {
        options.ForwardedHeaders =
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.RequireHeaderSymmetry = true;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var proxy in TrustedProxies)
        {
            options.KnownProxies.Add(proxy);
        }
    }
}
