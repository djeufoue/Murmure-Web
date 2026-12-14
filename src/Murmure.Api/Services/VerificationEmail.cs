using System.Net;
using System.Net.Mail;
using System.Text;

namespace Murmure.Api.Services;

public sealed class VerificationEmail
{
    private readonly IConfiguration configuration;
    private readonly DevInbox inbox;
    public bool IsDemo { get; }

    public VerificationEmail(IConfiguration configuration, DevInbox inbox)
    {
        this.configuration = configuration;
        this.inbox = inbox;
        var mode = configuration["Email:Delivery"] ?? "Demo";
        if (mode != "Demo" && mode != "Smtp")
            throw new InvalidOperationException("Mode email invalide : Demo ou Smtp attendu.");
        IsDemo = mode == "Demo";
    }

    public async Task SendAsync(
        LoginChallenge challenge,
        string code,
        CancellationToken cancellationToken
    )
    {
        if (IsDemo)
        {
            inbox.Add(challenge.Id, challenge.Email, code, challenge.ExpiresAt);
            return;
        }

        var vaultReset = challenge.Purpose == "vault";
        await DeliverAsync(
            challenge.Email,
            configuration["Email:Smtp:FromName"] ?? "Murmure",
            vaultReset ? "Réinitialisation du coffre Murmure"
                : challenge.Purpose == "reset" ? "Définir votre mot de passe Murmure"
                : "Confirmer votre inscription à Murmure",
            vaultReset
                ? $"Ce code remplace votre coffre et rend vos anciens messages inaccessibles sur le nouveau coffre. Ne le communiquez à personne. Il expire dans 10 minutes. Si vous n’êtes pas à l’origine de la demande, ignorez cet email.\n\n{code}"
                : $"Votre code pour {(challenge.Purpose == "reset" ? "définir un mot de passe" : "créer un compte")} : {code}\n\nIl expire dans 10 minutes et ne peut être utilisé qu’une fois. Ne le partagez avec personne.\n\nSi vous n’avez pas demandé ce code, ignorez cet email.",
            cancellationToken
        );
    }

    public const string ReminderSender = "Informations";

    public Task SendReminderAsync(
        string recipient,
        string subject,
        string body,
        CancellationToken cancellationToken
    ) =>
        IsDemo
            ? Task.CompletedTask
            : DeliverAsync(recipient, ReminderSender, subject, body, cancellationToken);

    private async Task DeliverAsync(
        string recipient,
        string displayName,
        string subject,
        string body,
        CancellationToken cancellationToken
    )
    {
        ValidateSmtpConfiguration(configuration);
        var settings = configuration.GetSection("Email:Smtp");
        var sender = new MailAddress(settings["From"]!);

        using var message = new MailMessage
        {
            From = new MailAddress(sender.Address, displayName, Encoding.UTF8),
            Subject = subject,
            Body = body,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
            IsBodyHtml = false,
        };
        message.To.Add(recipient);

        using var client = new SmtpClient(settings["Host"], 587)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(settings["Username"], settings["Password"]),
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await client.SendMailAsync(message, timeout.Token);
    }

    public static void ValidateSmtpConfiguration(IConfiguration configuration)
    {
        var settings = configuration.GetSection("Email:Smtp");

        if (
            string.IsNullOrWhiteSpace(settings["Host"])
            || string.IsNullOrWhiteSpace(settings["Username"])
            || string.IsNullOrEmpty(settings["Password"])
            || !MailAddress.TryCreate(settings["From"], out _)
            || settings.GetValue<int>("Port") != 587
            || !settings.GetValue<bool>("UseSsl")
        )
        {
            throw new InvalidOperationException(
                "Configuration SMTP incomplète (port 587 et STARTTLS requis)."
            );
        }
    }
}
