using System.Net;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

public class AccountDataApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Download_returns_the_users_data()
    {
        var client = await _api.SignedInClientAsync("alice");

        var response = await client.GetAsync("/api/account/data");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var data = await response.Content.ReadFromJsonAsync<AccountDataExportDto>();
        Assert.Equal("alice", data!.Account.Username);
    }

    [Fact]
    public async Task The_access_token_stops_working_as_soon_as_the_account_is_deleted()
    {
        var client = await _api.SignedInClientAsync("alice");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/Teams/my-teams")).StatusCode);

        var delete = await client.DeleteAsync("/api/account");

        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/Teams/my-teams")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/Auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task An_Owner_gets_a_400_with_the_teams_to_hand_on()
    {
        var client = await _api.SignedInClientAsync("alice");
        (await client.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Tokyo Tigers" })).EnsureSuccessStatusCode();

        var delete = await client.DeleteAsync("/api/account");

        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        Assert.Contains("Tokyo Tigers", await delete.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_Steam_account_of_a_deleted_account_signs_in_to_a_new_empty_account()
    {
        var client = await _api.SignedInClientAsync("alice");
        (await client.DeleteAsync("/api/account")).EnsureSuccessStatusCode();

        var again = await _api.SignedInClientAsync("alice");
        var data = await (await again.GetAsync("/api/account/data")).Content.ReadFromJsonAsync<AccountDataExportDto>();
        Assert.Equal("alice", data!.Account.Username);
        Assert.Empty(data.Teams);
    }
}
