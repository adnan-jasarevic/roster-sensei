using RosterSensei.Domain.Enums;

namespace RosterSensei.Domain.Entities;

// One play in the team's stratbook, for one side of one map. Only the Owner, Captain, Officers and Coaches
// write strats; every member reads them and can add notes.
public class Strat
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    // One of MapPool.Maps, spelled as listed there.
    public string MapName { get; set; } = string.Empty;
    public MapSide Side { get; set; }

    // A premade round type from StratRoundTypes.Presets or one of the team's own, by name.
    public string RoundType { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    // What each of the five positions does in this strat. The positions' names are the team's own for the
    // strat's side, see StratPosition.
    public string? Position1 { get; set; }
    public string? Position2 { get; set; }
    public string? Position3 { get; set; }
    public string? Position4 { get; set; }
    public string? Position5 { get; set; }

    public string? Description { get; set; }

    // A video or anything else that shows the strat. Only http and https links.
    public string? Link { get; set; }

    public StratStatus Status { get; set; }

    public ICollection<StratNote> Notes { get; set; } = new List<StratNote>();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Goes up by one on every edit, so a save over someone else's newer changes is refused.
    public int Version { get; set; }
}

public enum StratStatus
{
    NotReady = 0,
    Ready = 1
}

// A short note on a strat. Any member can add one; the writer and the managers can delete it.
public class StratNote
{
    public int Id { get; set; }

    public int StratId { get; set; }
    public Strat Strat { get; set; } = null!;

    // Not a foreign key: the writer may leave the team or delete their account, and the note stays.
    public string AuthorId { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// A round type a team added next to the premade ones.
public class StratRoundType
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// The team's own name for one of the five positions on one side. A position without a row uses its default name.
public class StratPosition
{
    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    public MapSide Side { get; set; }

    // 1 to 5.
    public int Slot { get; set; }

    public string Name { get; set; } = string.Empty;
}

// Who plays one of the five positions on one side. A position has one player, and a player one position per
// side. It belongs to the membership, so it goes when the member leaves or is removed, or the team is deleted.
public class StratAssignment
{
    public int TeamId { get; set; }

    public MapSide Side { get; set; }

    // 1 to 5.
    public int Slot { get; set; }

    public string UserId { get; set; } = string.Empty;
    public TeamMember Member { get; set; } = null!;
}

public static class StratLimits
{
    public const int MaxNameLength = 100;
    public const int MaxRoundTypeLength = 30;
    public const int MaxPositionNameLength = 30;
    public const int MaxPositionTextLength = 1000;
    public const int MaxDescriptionLength = 4000;
    public const int MaxLinkLength = 500;
    public const int MaxNoteLength = 1000;

    public const int Positions = 5;

    // Far more than a team plays, low enough that one team can't fill the database.
    public const int MaxStrats = 1_000;
    public const int MaxNotesPerStrat = 200;
    public const int MaxCustomRoundTypes = 30;
}

public static class StratRoundTypes
{
    public static readonly IReadOnlyList<string> Presets = ["Setround", "Forcebuy", "Pistol", "Antieco", "Setup"];

    // The premade type with this name, ignoring case, or null.
    public static string? FindPreset(string name) =>
        Presets.FirstOrDefault(p => string.Equals(p, name.Trim(), StringComparison.OrdinalIgnoreCase));
}

public static class StratPositions
{
    private static readonly IReadOnlyList<string> DefaultT = ["Entry", "Second", "Support", "Lurker", "AWP"];
    private static readonly IReadOnlyList<string> DefaultCT = ["A anchor", "B anchor", "Rotator", "Support", "AWP"];

    // The five names a side starts with, in order.
    public static IReadOnlyList<string> DefaultNames(MapSide side) => side == MapSide.CT ? DefaultCT : DefaultT;
}
