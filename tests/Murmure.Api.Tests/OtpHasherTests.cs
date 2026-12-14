using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class OtpHasherTests : IDisposable
{
    private readonly string dataDirectory = Path.Combine(
        Path.GetTempPath(),
        "Murmure.UnitTests",
        Guid.NewGuid().ToString("N")
    );

    public OtpHasherTests()
    {
        Directory.CreateDirectory(dataDirectory);
    }

    [Fact]
    public void Hash_RemainsVerifiableAfterServiceRestart()
    {
        // Donnée synthétique : aucun code de connexion réel n'est utilisé.
        var initialService = new OtpHasher(dataDirectory);
        var initialHash = initialService.Hash("challenge-a", "synthetic-code");

        var restartedService = new OtpHasher(dataDirectory);
        var restartedHash = restartedService.Hash("challenge-a", "synthetic-code");

        Assert.True(initialHash == restartedHash);
    }

    [Fact]
    public void Hash_BindsCodeToItsChallenge()
    {
        var hasher = new OtpHasher(dataDirectory);

        var firstHash = hasher.Hash("challenge-a", "synthetic-code");
        var secondHash = hasher.Hash("challenge-b", "synthetic-code");

        Assert.True(firstHash != secondHash);
    }

    [Fact]
    public void Hash_ChangesWhenCodeChanges()
    {
        var hasher = new OtpHasher(dataDirectory);

        Assert.True(
            hasher.Hash("challenge-a", "synthetic-code")
                != hasher.Hash("challenge-a", "different-synthetic-code")
        );
    }

    [Fact]
    public void Hash_UsesIndependentSecretForEachInstallation()
    {
        var otherDirectory = Path.Combine(dataDirectory, "other-installation");
        Directory.CreateDirectory(otherDirectory);
        var firstHasher = new OtpHasher(dataDirectory);
        var secondHasher = new OtpHasher(otherDirectory);

        Assert.True(
            firstHasher.Hash("challenge-a", "synthetic-code")
                != secondHasher.Hash("challenge-a", "synthetic-code")
        );
    }

    public void Dispose()
    {
        // Le chemin est le dossier temporaire unique créé pour ce test.
        Directory.Delete(dataDirectory, recursive: true);
    }
}
