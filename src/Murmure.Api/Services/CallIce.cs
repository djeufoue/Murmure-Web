using System.Security.Cryptography;
using System.Text;

namespace Murmure.Api.Services;

public sealed class CallIce(IConfiguration config, TimeProvider clock)
{
    public bool Configured =>
        Uri.CheckHostName(config["Turn:Host"]) is UriHostNameType.Dns or UriHostNameType.IPv4
        && config["Turn:Secret"]?.Length >= 32;

    public object Settings()
    {
        var host = config["Turn:Host"];
        var secret = config["Turn:Secret"];
        var relay = config.GetValue<bool>("Turn:RelayOnly");
        var servers = new List<object>();
        if (Configured && secret != null)
        {
            var username =
                clock.GetUtcNow().AddHours(2).AddMinutes(5).ToUnixTimeSeconds()
                + ":"
                + Guid.NewGuid().ToString("N");
            var credential = Convert.ToBase64String(
                HMACSHA1.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(username))
            );
            if (!relay)
            {
                servers.Add(new { urls = $"stun:{host}:3478" });
            }
            var urls = new List<string>
            {
                $"turn:{host}:3478?transport=udp",
                $"turn:{host}:3478?transport=tcp",
            };
            if (config.GetValue<bool>("Turn:Tls"))
            {
                urls.Add($"turns:{host}:5349?transport=tcp");
            }
            servers.Add(
                new
                {
                    urls,
                    username,
                    credential,
                }
            );
        }
        else if (relay || !string.IsNullOrEmpty(host))
        {
            throw new InvalidOperationException("Configuration TURN incomplète.");
        }
        return new { iceServers = servers, iceTransportPolicy = relay ? "relay" : "all" };
    }
}
