using System.Text;

namespace RosterSensei.Domain.Entities;

// A team one of our teams plays against. Belongs to that team: two teams' "NAVI" are separate records.
// Made on its own the first time a match is saved against a new name.
public class Opponent
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    // The name its matches show.
    public string Name { get; set; } = string.Empty;

    // Scouting notes, written by the team.
    public string? Notes { get; set; }

    // Every name that means this opponent: its own, and the ones it was merged with or renamed from.
    public ICollection<OpponentName> Names { get; set; } = new List<OpponentName>();

    public ICollection<Match> Matches { get; set; } = new List<Match>();

    // Goes up by one on every edit, so a save over someone else's newer changes is refused.
    public int Version { get; set; }
}

public class OpponentName
{
    public int Id { get; set; }

    public int OpponentId { get; set; }
    public Opponent Opponent { get; set; } = null!;

    // The opponent's team again, so a unique index can keep a name to one opponent per team.
    public int TeamId { get; set; }

    // As it was typed.
    public string Name { get; set; } = string.Empty;

    // What names are compared by: see KeyOf.
    public string Key { get; set; } = string.Empty;

    // "Natus Vincere", "natus vincere" and "NatusVincere" are the same name. The AddOpponents migration
    // does the same in SQL.
    public static string KeyOf(string name)
    {
        var key = new StringBuilder(name.Length);
        foreach (var c in name)
            if (!char.IsWhiteSpace(c))
                key.Append(char.ToLowerInvariant(c));
        return key.ToString();
    }

    // Names calendars and people use while the opponent isn't known yet. Matches with one have no opponent.
    private static readonly HashSet<string> Placeholders = ["", "tbd", "tba", "unknown", "unknownopponent"];

    public static bool IsPlaceholder(string key) => Placeholders.Contains(key);
}

public static class OpponentLimits
{
    public const int MaxNameLength = 100;
    public const int MaxNotesLength = 4000;
}
