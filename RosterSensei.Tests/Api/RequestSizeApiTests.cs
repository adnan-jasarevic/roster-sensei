using System.Net;
using System.Text;
using System.Text.Json;

namespace RosterSensei.Tests.Api;

// Body size limits. Only Kestrel enforces them, so these tests run on it instead of the in-memory server.
public class RequestSizeApiTests : IDisposable
{
    // Signing in needs the in-memory server's https address; the token works on both, as they share a database.
    private readonly ApiFactory _inMemory = new();
    private readonly ApiFactory _api;

    public RequestSizeApiTests()
    {
        _inMemory.CreateClient();
        _api = new ApiFactory(shareDatabaseWith: _inMemory);
        _api.UseKestrel(0);
        _api.StartServer();
    }

    public void Dispose()
    {
        _api.Dispose();
        _inMemory.Dispose();
    }

    private static StringContent Json(int size) =>
        new($"{{\"returnUrl\":\"{new string('a', size)}\"}}", Encoding.UTF8, "application/json");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_body_over_1_MB_is_refused_without_signing_in(bool chunked)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/steam") { Content = Json(1_100_000) };
        request.Headers.TransferEncodingChunked = chunked;

        var response = await _api.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(413, body.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task A_body_under_1_MB_is_read()
    {
        var response = await _api.CreateClient().PostAsync("/api/Auth/steam", Json(900_000));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(1_500_000, false)]
    [InlineData(2_100_000, true)]
    public async Task A_calendar_import_may_be_up_to_2_MB(int size, bool refused)
    {
        var signedIn = await _inMemory.SignedInClientAsync("Ana");
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;

        // Sends the body only once the server asks for it. Otherwise a refusal can close the connection
        // mid-upload, and the test sees a broken pipe instead of the 413.
        client.DefaultRequestHeaders.ExpectContinue = true;

        var response = await client.PostAsync("/api/teams/1/events/import", Json(size));

        Assert.Equal(refused, response.StatusCode == HttpStatusCode.RequestEntityTooLarge);
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True((int)response.StatusCode < 500);
    }
}
