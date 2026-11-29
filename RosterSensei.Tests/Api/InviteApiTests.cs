using RosterSensei.Application.DTOs;
using System.Net;
using System.Net.Http.Json;

namespace RosterSensei.Tests.Api;

// The team invite list and cancel endpoints through HTTP: routing and permissions.
public class InviteApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Owner_lists_and_cancels_a_pending_invite()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");
        var carol = await _api.SignedInClientAsync("carol");

        var created = await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        created.EnsureSuccessStatusCode();
        var teamId = (await created.Content.ReadFromJsonAsync<TeamDto>())!.Id;

        (await alice.PostAsJsonAsync($"/api/Teams/{teamId}/members", new AddTeamMemberDto { UserEmail = ApiFactory.EmailOf("bob") })).EnsureSuccessStatusCode();

        var pending = Assert.Single((await alice.GetFromJsonAsync<List<TeamPendingInviteDto>>($"/api/Teams/{teamId}/invites"))!);
        Assert.Equal(ApiFactory.EmailOf("bob"), pending.Email);
        Assert.True(pending.ExpiresAt > DateTime.UtcNow.AddHours(71));

        // Someone outside the team can neither see nor cancel it, nor learn whether an email is registered.
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.GetAsync($"/api/Teams/{teamId}/invites")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.DeleteAsync($"/api/Teams/{teamId}/invites/{pending.InviteId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.PostAsJsonAsync($"/api/Teams/{teamId}/members", new AddTeamMemberDto { UserEmail = "nobody@example.com" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await alice.DeleteAsync($"/api/Teams/{teamId}/invites/{pending.InviteId}")).StatusCode);
        Assert.Empty((await bob.GetFromJsonAsync<List<TeamInviteDto>>("/api/Teams/my-invites"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.DeleteAsync($"/api/Teams/{teamId}/invites/{pending.InviteId}")).StatusCode);
    }
}
