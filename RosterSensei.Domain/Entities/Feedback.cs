namespace RosterSensei.Domain.Entities;

// A message a user sent from the feedback form. Only the admin (Feedback:AdminSteamId) can read them.
public class Feedback
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    // The page the form was opened on (e.g. "/calendar"), to know what the message is about.
    public string? Page { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class FeedbackLimits
{
    public const int MaxMessageLength = 1000;
    public const int MaxPageLength = 100;

    // Per user, counted in the database so it still holds after the API restarts (the rate limiter doesn't).
    public const int MaxPerDay = 10;
}
