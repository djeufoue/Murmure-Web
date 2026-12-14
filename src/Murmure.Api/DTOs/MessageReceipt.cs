namespace Murmure.Api.DTOs;

public sealed record MessageReceipt(string[] MessageIds, bool Read, bool Played = false);
