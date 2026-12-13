using System.Net;
using System.Net.Http.Json;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests.Api;

// The signed-in user's own account: their Steam account and the display name teammates see.
public class AccountApiTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task The_account_shows_the_display_name_and_Steam_account()
    {
        var alice = await _api.SignedInClientAsync("alice");

        var account = await alice.GetFromJsonAsync<AccountDto>("/api/Account");

        Assert.Equal("alice", account!.DisplayName);
        Assert.Equal(ApiFactory.SteamIdOf("alice"), account.Steam.SteamId);
        Assert.True(account.Steam.Verified);
    }

    [Fact]
    public async Task The_display_name_can_be_changed_and_teammates_see_it()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var team = await (await alice.PostAsJsonAsync("/api/Teams", new CreateTeamDto { Name = "Sensei Five" })).Content.ReadFromJsonAsync<TeamDto>();

        var response = await alice.PutAsJsonAsync("/api/Account/display-name", new ChangeDisplayNameDto { DisplayName = "  Alice the Great " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Alice the Great", (await response.Content.ReadFromJsonAsync<AccountDto>())!.DisplayName);
        var members = await alice.GetFromJsonAsync<List<TeamMemberDto>>($"/api/Teams/{team!.Id}/members");
        Assert.Equal("Alice the Great", Assert.Single(members!).Username);
    }

    [Fact]
    public async Task A_name_someone_else_uses_is_a_409_whatever_the_case()
    {
        var alice = await _api.SignedInClientAsync("alice");
        await _api.SignedInClientAsync("bob");

        var response = await alice.PutAsJsonAsync("/api/Account/display-name", new ChangeDisplayNameDto { DisplayName = "BOB" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Keeping_your_own_name_in_another_case_is_fine()
    {
        var alice = await _api.SignedInClientAsync("alice");

        var response = await alice.PutAsJsonAsync("/api/Account/display-name", new ChangeDisplayNameDto { DisplayName = "Alice" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("a\u0000bc")]
    [InlineData("123456789012345678901234567890123")]
    [InlineData("deleted PLAYER")]
    public async Task A_bad_name_is_a_400(string name)
    {
        var alice = await _api.SignedInClientAsync("alice");

        var response = await alice.PutAsJsonAsync("/api/Account/display-name", new ChangeDisplayNameDto { DisplayName = name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Two_users_taking_the_same_name_at_once_end_with_one_owner()
    {
        var alice = await _api.SignedInClientAsync("alice");
        var bob = await _api.SignedInClientAsync("bob");

        var results = await Task.WhenAll(
            alice.PutAsJsonAsync("/api/Account/display-name", new ChangeDisplayNameDto { DisplayName = "sensei" }),
            bob.PutAsJsonAsync("/api/Account/display-name", new ChangeDisplayNameDto { DisplayName = "sensei" }));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("GET", "/api/Account")]
    [InlineData("PUT", "/api/Account/display-name")]
    public async Task The_account_needs_a_token(string method, string path)
    {
        var response = await _api.CreateHttpsClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
