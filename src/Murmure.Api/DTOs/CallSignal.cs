namespace Murmure.Api.DTOs;

public sealed record CallSignal(
    string ConversationId,
    Guid Id,
    string Action,
    bool Video = false,
    string? Data = null
);
