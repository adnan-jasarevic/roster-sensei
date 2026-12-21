namespace RosterSensei.Application.Interfaces;

// What a valid state says: which sign-in it belongs to and until when it works.
public sealed record SteamSignInTicket(string Id, DateTime ExpiresAt);

// States tie a Steam sign-in to the browser that started it. Without them, someone could send a victim a link
// that finishes the attacker's own Steam sign-in in the victim's browser, so the victim would unknowingly use
// the attacker's account.
// A state carries everything needed to check it, so starting a sign-in stores nothing and no number of
// started sign-ins can get in the way of others. Only finished ones are stored, so each works once.
public interface ISteamSignInStateStore
{
    // browserKey is the secret kept in the browser's cookie; returnPage is the page Steam sends the user back to.
    // linkingUserId is set when a signed-in user is linking Steam to their account rather than signing in, so
    // a state for linking only works for that user, and a state for signing in can't be used to link.
    string Issue(string browserKey, string returnPage, string? linkingUserId = null);

    // Null unless the state was issued to this browser for exactly this page (and user, when linking) and
    // hasn't expired.
    SteamSignInTicket? Read(string state, string browserKey, string returnPage, string? linkingUserId = null);

    // Uses the sign-in up. Of two requests racing with the same one, only one gets true.
    // Call it only once Steam has confirmed the reply.
    Task<bool> TryUseAsync(SteamSignInTicket ticket);

    // Forgets used sign-ins that have expired and couldn't be used again anyway. Returns how many.
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}
