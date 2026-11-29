namespace RosterSensei.Application.Interfaces;

public interface IDemoImportRepository
{
    // Where this team already imported the demo with this fingerprint, or null.
    Task<(int MatchId, int MapOrder, string OpponentName)?> FindImportAsync(int teamId, string fingerprint);

}
