using System.Net;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

// /api/teams/{teamId}/stratbook through HTTP: routing, the validation filter and the status codes.
public class StratbookApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private static object Strat(string name, int version = 0, string? link = null) => new
    {
        mapName = "inferno",
        side = "CT",
        roundType = "Setup",
        name,
        positions = new[] { "Banana", null, "Mid", "A site", "AWP pit" },
        description = "Hold banana with two.",
        link,
        status = "Ready",
        version
    };

    [Fact]
    public async Task Strats_notes_positions_and_round_types_work_end_to_end()
    {
        var client = await _api.SignedInClientAsync("alice");
        var created = await client.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        var url = $"/api/teams/{(await created.Content.ReadFromJsonAsync<TeamDto>())!.Id}/stratbook";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{url}/strats", Strat(" "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{url}/strats", Strat("Hold", link: "javascript:alert(1)"))).StatusCode);
        var added = await client.PostAsJsonAsync($"{url}/strats", Strat("Banana hold", link: "https://youtu.be/abc"));
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        var book = (await client.GetFromJsonAsync<StratbookDto>(url))!;
        var strat = Assert.Single(book.Strats);
        Assert.Equal(("Inferno", "CT", "Setup", "Ready"), (strat.MapName, strat.Side, strat.RoundType, strat.Status));

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"{url}/strats/{strat.Id}", Strat("Banana stack", strat.Version))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"{url}/strats/{strat.Id}", Strat("Old", strat.Version))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{url}/strats/{strat.Id}/notes", new { text = "" })).StatusCode);
        var note = await client.PostAsJsonAsync($"{url}/strats/{strat.Id}/notes", new { text = "Molly first" });
        Assert.Equal(HttpStatusCode.OK, note.StatusCode);
        var noteId = (await note.Content.ReadFromJsonAsync<StratNoteDto>())!.Id;
        Assert.Single((await client.GetFromJsonAsync<List<StratNoteDto>>($"{url}/strats/{strat.Id}/notes"))!);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"{url}/strats/{strat.Id}/notes/{noteId}")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{url}/positions", new { sides = new { T = new { names = new[] { "a", "b" } } } })).StatusCode);
        // Anonymous types would be sent with lowercase names; the sides are spelled "T" and "CT".
        var sides = new { sides = new Dictionary<string, object> { ["CT"] = new { names = new[] { "Connector", "B anchor", "Rotator", "Support", "AWP" } } } };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"{url}/positions", sides)).StatusCode);
        Assert.Equal("Connector", (await client.GetFromJsonAsync<StratbookDto>(url))!.Sides["CT"].Positions[0]);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{url}/round-types", new { name = "Eco" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{url}/round-types", new { name = "eco" })).StatusCode);
        var eco = (await client.GetFromJsonAsync<StratbookDto>(url))!.RoundTypes.Single(t => t.Custom);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"{url}/round-types/{eco.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"{url}/strats/{strat.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{url}/strats/{strat.Id}")).StatusCode);
    }

    [Fact]
    public async Task Someone_outside_the_team_gets_403_and_signed_out_401()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var created = await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Alpha Team" });
        var url = $"/api/teams/{(await created.Content.ReadFromJsonAsync<TeamDto>())!.Id}/stratbook";
        var bob = await _api.SignedInClientAsync("bob");

        Assert.Equal(HttpStatusCode.Forbidden, (await bob.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.PostAsJsonAsync($"{url}/strats", Strat("Mine"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync(url)).StatusCode);
    }
}
