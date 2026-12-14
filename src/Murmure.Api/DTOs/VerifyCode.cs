namespace Murmure.Api.DTOs;

public sealed record VerifyCode(string ChallengeId, string Code, string Password);
