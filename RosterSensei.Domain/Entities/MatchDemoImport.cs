namespace RosterSensei.Domain.Entities;

// The stats read from one map's demo. The demo file itself is read in the browser and not kept.
// A match's lineup totals are the sums over all of its imported maps.
public class MatchDemoImport
{
    public int Id { get; set; }

    public int MatchId { get; set; }
    public Match Match { get; set; } = null!;

    // Copied from the match, so a demo can be imported only once per team.
    public int TeamId { get; set; }

    // Which map of the match this demo is (MatchMap.Order), and its name when imported. Editing the
    // match so that this map is gone or renamed removes the import.
    public int MapOrder { get; set; }
    public string MapName { get; set; } = string.Empty;

    // SHA-256 of the demo file, as lowercase hex.
    public string Fingerprint { get; set; } = string.Empty;

    // The CS2 patch the demo was recorded on, and the parser version that read it.
    public int? PatchVersion { get; set; }
    public string ParserVersion { get; set; } = string.Empty;

    public int Rounds { get; set; }

    public string ImportedByUserId { get; set; } = string.Empty;
    public DateTime ImportedAt { get; set; }

    public ICollection<DemoPlayerStats> Players { get; set; } = new List<DemoPlayerStats>();

    // Empty when the demo was imported before rounds were read, or its rounds couldn't be followed.
    public ICollection<DemoRound> RoundLog { get; set; } = new List<DemoRound>();
}

// One round of an imported map, from our side.
public class DemoRound
{
    public int Id { get; set; }

    public int MatchDemoImportId { get; set; }
    public MatchDemoImport MatchDemoImport { get; set; } = null!;

    public int Number { get; set; }
    public bool OurSideCt { get; set; }
    public bool Won { get; set; }
    public OpeningDuel Opening { get; set; }
}

// Who lost a player first in a round. A round we got the first kill in is played 5v4.
public enum OpeningDuel
{
    // Nobody died.
    None = 0,
    // They lost a player first: 5v4.
    Won = 1,
    // We lost a player first: 4v5.
    Lost = 2
}

// One of our players on one imported map.
public class DemoPlayerStats
{
    public int Id { get; set; }

    public int MatchDemoImportId { get; set; }
    public MatchDemoImport MatchDemoImport { get; set; } = null!;

    public string UserId { get; set; } = string.Empty;
    public string SteamId { get; set; } = string.Empty;

    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Assists { get; set; }
    public int Damage { get; set; }
    public int HeadshotKills { get; set; }

    // Rounds this player got the first kill in, and rounds they were the first to die in. Null when the
    // import has no round log.
    public int? OpeningKills { get; set; }
    public int? FirstDeaths { get; set; }
}
