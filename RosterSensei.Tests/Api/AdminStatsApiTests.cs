using System.Net;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

// Only the admin (Feedback:AdminSteamId) can see the usage numbers.
public class AdminStatsApiTests : IDisposable
{
    private const string Path = "/api/admin/stats";

    private readonly ApiFactory _api = new(new Dictionary<string, string> { ["Feedback:AdminSteamId"] = ApiFactory.SteamIdOf("admin") });

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task The_admin_sees_the_totals()
    {
        var admin = await _api.SignedInClientAsync("admin");
        (await admin.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Sensei Five" })).EnsureSuccessStatusCode();

        var stats = await admin.GetFromJsonAsync<AdminStatsDto>(Path);

        Assert.Equal((1, 0), (stats!.Accounts, stats.AccountsWithoutDate));
        Assert.Equal(1, stats.Teams);
        // New accounts get their date when they're made.
        Assert.Equal(1, stats.SignUps.Sum(d => d.Count));
    }

    [Fact]
    public async Task Everyone_else_gets_404()
    {
        var alice = await _api.SignedInClientAsync("alice");

        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateHttpsClient().GetAsync(Path)).StatusCode);
    }
}
