using RosterSensei.Application.Interfaces;

namespace RosterSensei.Tests.Infrastructure;

// Records which accounts were forgotten; every account counts as active.
public sealed class FakeActiveUsers : IActiveUsers
{
    public List<string> Forgotten { get; } = new();

    public Task<bool> IsActiveAsync(string userId, CancellationToken cancellationToken = default) => Task.FromResult(true);

    public void Forget(string userId) => Forgotten.Add(userId);
}
