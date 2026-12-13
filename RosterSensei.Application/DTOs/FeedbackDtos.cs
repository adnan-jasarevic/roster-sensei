namespace RosterSensei.Application.DTOs;

public class SendFeedbackDto
{
    public string Message { get; set; } = string.Empty;
    public string? Page { get; set; }
}

public class FeedbackDto
{
    public int Id { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Page { get; set; }
    public DateTime CreatedAt { get; set; }

    // Who sent it: their username and, when linked, their Steam name and ID.
    public string Username { get; set; } = string.Empty;
    public string? SteamName { get; set; }
    public string? SteamId { get; set; }
}
