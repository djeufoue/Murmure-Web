namespace Murmure.Api.Services;

public sealed class EncryptedFileStorage(string dataDirectory)
{
    // Keep the original directory so previously stored voice messages remain accessible.
    private readonly string directory = Path.Combine(dataDirectory, "Audio");
    public const int MaximumCiphertextLength = 12 * 1024 * 1024;

    public string FilePath(string messageId)
    {
        if (!Guid.TryParse(messageId, out var id))
            throw new ArgumentException("Identifiant invalide.");
        return Path.Combine(directory, id.ToString("N") + ".pgp");
    }

    public async Task SaveAsync(string messageId, string ciphertext)
    {
        Directory.CreateDirectory(directory);
        var path = FilePath(messageId);
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, ciphertext);
            File.Move(temporaryPath, path, overwrite: false);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    public void Remove(string messageId) => File.Delete(FilePath(messageId));
}
