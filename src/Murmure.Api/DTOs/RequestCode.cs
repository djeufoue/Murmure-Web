namespace Murmure.Api.DTOs;

public sealed record RequestCode(string Email, string Purpose = "register");
