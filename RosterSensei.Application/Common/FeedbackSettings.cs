namespace RosterSensei.Application.Common;

// Feedback:AdminSteamId, the Steam account that can read feedback. Kept in server settings rather than in
// the code. Nobody can read it while it's empty.
public sealed class FeedbackSettings
{
    public string? AdminSteamId { get; }

    public FeedbackSettings(string? adminSteamId)
    {
        AdminSteamId = string.IsNullOrWhiteSpace(adminSteamId) ? null : adminSteamId.Trim();
    }
}
