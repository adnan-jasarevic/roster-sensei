using RosterSensei.Application.DTOs;
using System.Net;
using System.Net.Http.Json;

namespace RosterSensei.Tests.Api;

// Invite links through HTTP: routing and permissions.
public class InviteApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task A_player_joins_with_a_link_and_the_owner_can_cancel_others()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");
        var carol = await _api.SignedInClientAsync("carol");

        var created = await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        created.EnsureSuccessStatusCode();
        var teamId = (await created.Content.ReadFromJsonAsync<TeamDto>())!.Id;

        var link = await (await alice.PostAsync($"/api/Teams/{teamId}/invites", null)).Content.ReadFromJsonAsync<CreatedInviteDto>();
        Assert.True(link!.ExpiresAt > DateTime.UtcNow.AddHours(71));

        var preview = await bob.GetFromJsonAsync<InvitePreviewDto>($"/api/Teams/join/{link.Token}");
        Assert.Equal("Alpha Team", preview!.TeamName);
        Assert.Equal("alice", preview.SenderUsername);

        var joined = await bob.PostAsync($"/api/Teams/join/{link.Token}", null);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.Equal(teamId, (await joined.Content.ReadFromJsonAsync<JoinedTeamDto>())!.TeamId);
        Assert.Single((await bob.GetFromJsonAsync<List<TeamDto>>("/api/Teams/my-teams"))!);

        // Used up: nobody else gets in with it.
        Assert.Equal(HttpStatusCode.NotFound, (await carol.PostAsync($"/api/Teams/join/{link.Token}", null)).StatusCode);

        // A second link: someone outside the team can neither see nor cancel it, and a Player can't make one.
        (await alice.PostAsync($"/api/Teams/{teamId}/invites", null)).EnsureSuccessStatusCode();
        var pending = Assert.Single((await alice.GetFromJsonAsync<List<TeamPendingInviteDto>>($"/api/Teams/{teamId}/invites"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.GetAsync($"/api/Teams/{teamId}/invites")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.DeleteAsync($"/api/Teams/{teamId}/invites/{pending.InviteId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.PostAsync($"/api/Teams/{teamId}/invites", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await alice.DeleteAsync($"/api/Teams/{teamId}/invites/{pending.InviteId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.DeleteAsync($"/api/Teams/{teamId}/invites/{pending.InviteId}")).StatusCode);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Opening_a_link_needs_a_token(string method)
    {
        var response = await _api.CreateHttpsClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/Teams/join/abc"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Email_invites_are_gone()
    {
        var alice = await _api.SignedInClientAsync("alice");

        Assert.False((await alice.GetAsync("/api/Teams/my-invites")).IsSuccessStatusCode);
        Assert.False((await alice.PostAsJsonAsync("/api/Teams/1/members", new { userEmail = "bob@example.com" })).IsSuccessStatusCode);
    }
}
