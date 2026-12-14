using System.Globalization;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class ContactHandleTests
{
    [Theory]
    [InlineData(" Alice ", "alice")]
    [InlineData("@ALICE", "alice")]
    [InlineData("  @Adrien.Test-1  ", "adrien.test-1")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Normalize_ReturnsCanonicalHandle(string? input, string expected)
    {
        // Act : normaliser la saisie du contact.
        var normalized = ContactHandle.Normalize(input);

        // Assert : les variantes désignent le même pseudonyme.
        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void Normalize_DoesNotDependOnServerCulture()
    {
        var previousCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.Equal("alice", ContactHandle.Normalize("ALICE"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }
}
