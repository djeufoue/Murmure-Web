namespace Murmure.Api.Services;

public static class ContactHandle
{
    public static string Normalize(string? handle) =>
        (handle ?? "").Trim().TrimStart('@').ToLowerInvariant();
}
