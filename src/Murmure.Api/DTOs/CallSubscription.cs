namespace Murmure.Api.DTOs;

public sealed record CallSubscription(string Endpoint, string P256dh, string Auth);
