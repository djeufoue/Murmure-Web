namespace Murmure.Api.DTOs;

public sealed record ResetVault(
    string ChallengeId,
    string Code,
    int KeyVersion,
    string PublicKey,
    string KeyBackup,
    bool ConfirmLoss
);
