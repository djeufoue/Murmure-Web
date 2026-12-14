using System.Security.Cryptography;
using System.Text;

namespace Murmure.Api.Services;

public sealed class OtpHasher
{
    private readonly byte[] secret;

    public OtpHasher(string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "otp.key");

        if (!File.Exists(path))
        {
            File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(32));
        }

        secret = File.ReadAllBytes(path);
    }

    public string Hash(string id, string code) =>
        Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(id + ":" + code)));
}
