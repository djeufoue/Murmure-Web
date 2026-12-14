using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.DTOs;

public record SendMessage(
    string Id,
    string Ciphertext,
    int Revision,
    string? AudioCiphertext = null,
    string? AttachmentCiphertext = null,
    int SenderVersion = 0,
    int RecipientVersion = 0
);
