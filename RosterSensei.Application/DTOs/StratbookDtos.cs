namespace RosterSensei.Application.DTOs;

// Response of GET /api/teams/{teamId}/stratbook: everything the Stratbook tab shows, apart from the notes.
public class StratbookDto
{
    // The maps strats can be made for, in the pool's order.
    public List<string> Maps { get; set; } = new();

    // The positions and who plays them, by side: always both "T" and "CT".
    public Dictionary<string, StratSideDto> Sides { get; set; } = new();

    // The premade types first, then the team's own ones.
    public List<StratRoundTypeDto> RoundTypes { get; set; } = new();

    public List<StratDto> Strats { get; set; } = new();

    // So the page knows which notes the caller wrote.
    public string CurrentUserId { get; set; } = string.Empty;
}

public class StratSideDto
{
    // The five positions' names, in order.
    public List<string> Positions { get; set; } = new();

    // Who plays each position, in the same order. Null where nobody is assigned.
    public List<StratPlayerDto?> Players { get; set; } = new();
}

public class StratPlayerDto
{
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
}

public class StratRoundTypeDto
{
    // Null for a premade type.
    public int? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Custom { get; set; }
    // How many strats use it.
    public int StratCount { get; set; }
}

public class StratDto
{
    public int Id { get; set; }
    public string MapName { get; set; } = string.Empty;
    // "T" or "CT".
    public string Side { get; set; } = string.Empty;
    public string RoundType { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    // Always five, one per position, null where nothing is written.
    public List<string?> Positions { get; set; } = new();
    public string? Description { get; set; }
    public string? Link { get; set; }
    // "NotReady" or "Ready".
    public string Status { get; set; } = string.Empty;
    public int NoteCount { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int Version { get; set; }
}

// Body of POST /api/teams/{teamId}/stratbook/strats and PUT .../strats/{stratId}.
public class SaveStratDto
{
    public string MapName { get; set; } = string.Empty;
    public string Side { get; set; } = string.Empty;
    public string RoundType { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    // Up to five, in position order.
    public List<string?> Positions { get; set; } = new();
    public string? Description { get; set; }
    public string? Link { get; set; }
    public string Status { get; set; } = "NotReady";
    // The version the edit started from. Not used when adding a strat.
    public int Version { get; set; }
}

public class StratNoteDto
{
    public int Id { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class AddStratNoteDto
{
    public string Text { get; set; } = string.Empty;
}

// Body of PUT /api/teams/{teamId}/stratbook/positions.
public class SaveStratPositionsDto
{
    // By side, "T" and "CT". A side that is left out stays as it is.
    public Dictionary<string, SaveStratSideDto> Sides { get; set; } = new();
}

public class SaveStratSideDto
{
    // Five names, in order.
    public List<string> Names { get; set; } = new();

    // The user ID of who plays each position, in the same order, null for nobody. Left out: nothing changes.
    public List<string?>? PlayerIds { get; set; }
}

public class AddStratRoundTypeDto
{
    public string Name { get; set; } = string.Empty;
}
