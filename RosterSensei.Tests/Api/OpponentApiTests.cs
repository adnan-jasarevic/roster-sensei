using System.Net;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

// /api/Opponents through HTTP: routing, the validation filter and the status codes.
public class OpponentApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Opponents_are_listed_renamed_and_merged()
    {
        var client = await _api.SignedInClientAsync("alice");
        var created = await client.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        var url = $"/api/Opponents/{(await created.Content.ReadFromJsonAsync<TeamDto>())!.Id}";
        foreach (var name in new[] { "NAVI", "Natus Vincere", "Osaka Oni" })
        {
            (await client.PostAsJsonAsync(url.Replace("Opponents", "Matches"),
                new { opponentName = name, scheduledDate = DateTime.UtcNow.AddDays(1), status = 0, type = 0, bestOf = 1 })).EnsureSuccessStatusCode();
        }
        var opponents = (await client.GetFromJsonAsync<List<OpponentDto>>(url))!;
        var (full, navi, oni) = (opponents[0], opponents[1], opponents[2]);

        async Task<HttpStatusCode> SaveAsync(string name, string? notes = null) =>
            (await client.PutAsJsonAsync($"{url}/{oni.Id}", new { name, notes, version = oni.Version })).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync("  "));
        Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync("Osaka Oni", new string('x', 4001)));
        Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync("navi"));
        Assert.Equal(HttpStatusCode.OK, await SaveAsync("Osaka", "Notes"));
        Assert.Equal(HttpStatusCode.Conflict, await SaveAsync("Osaka", "Other notes"));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{url}/{navi.Id}/merge", new { intoOpponentId = navi.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{url}/{navi.Id}/merge", new { intoOpponentId = full.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"{url}/{navi.Id}/merge", new { intoOpponentId = full.Id })).StatusCode);

        opponents = (await client.GetFromJsonAsync<List<OpponentDto>>(url))!;
        Assert.Equal(["Natus Vincere", "Osaka"], opponents.Select(o => o.Name));
        var other = Assert.Single(opponents[0].OtherNames);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"{url}/{full.Id}/names/{other.Id}")).StatusCode);
    }

    [Fact]
    public async Task Someone_outside_the_team_gets_403_and_signed_out_401()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var created = await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        var url = $"/api/Opponents/{(await created.Content.ReadFromJsonAsync<TeamDto>())!.Id}";
        var bob = await _api.SignedInClientAsync("bob");

        Assert.Equal(HttpStatusCode.Forbidden, (await bob.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync(url)).StatusCode);
    }
}
