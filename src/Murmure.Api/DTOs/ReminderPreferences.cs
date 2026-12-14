namespace Murmure.Api.DTOs;

public sealed record ReminderPreferences(
    bool Enabled,
    int Hours,
    string? Subject = null,
    string? Body = null
)
{
    public bool ValidText()
    {
        if (
            Subject is not null
            && (
                Subject.Length > 100
                || Subject.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029')
            )
        )
        {
            return false;
        }

        return Body is null
            || (
                Body.Length <= 500
                && !Body.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
            );
    }

    public void ApplyText(Account account)
    {
        // Older clients only send the delay and activation flag. Preserve their existing text.
        if (Subject is not null)
        {
            account.ReminderSubject = string.IsNullOrWhiteSpace(Subject)
                ? Account.DefaultReminderSubject
                : Subject.Trim();
        }

        if (Body is not null)
        {
            account.ReminderBody = Body.Trim();
        }
    }

    public bool ValidHours() => Hours is >= 1 and <= 72;
}
