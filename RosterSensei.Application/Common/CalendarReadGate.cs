namespace RosterSensei.Application.Common;

// Reading a linked calendar holds the whole file in memory, and Ical.Net's parsed copy of it is several times
// bigger. The server has 512 MB, so only a couple are read at the same time, whoever asked; the rest wait.
// One per server: registered as a singleton.
public sealed class CalendarReadGate
{
    public const int MaxConcurrentReads = 2;

    private readonly SemaphoreSlim _slots = new(MaxConcurrentReads, MaxConcurrentReads);

    // False when no slot came free within the wait.
    public Task<bool> EnterAsync(TimeSpan wait) => _slots.WaitAsync(wait);

    public void Leave() => _slots.Release();
}
