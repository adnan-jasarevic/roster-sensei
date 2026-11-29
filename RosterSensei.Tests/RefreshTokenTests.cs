using RosterSensei.Infrastructure.Repositories;
using RosterSensei.Infrastructure.Services;
using RosterSensei.Tests.Infrastructure;

namespace RosterSensei.Tests;

// Rotating refresh tokens: each refresh replaces the token, a replaced token used again revokes the whole
// login, and expired ones are cleaned up.
public class RefreshTokenTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _alice;

    public RefreshTokenTests()
    {
        _alice = _db.AddUser("alice");
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_refresh_replaces_the_token_with_a_new_one()
    {
        var issued = await _db.RefreshTokens().IssueAsync(_alice);

        var outcome = await _db.RefreshTokens().RotateAsync(issued.Token);

        Assert.Equal(RefreshStatus.Rotated, outcome.Status);
        Assert.Equal(_alice, outcome.UserId);
        Assert.NotEqual(issued.Token, outcome.Token!.Token);
        Assert.Equal(RefreshStatus.Rotated, (await _db.RefreshTokens().RotateAsync(outcome.Token.Token)).Status);
    }

    [Fact]
    public async Task The_database_holds_only_a_hash_of_the_token()
    {
        var issued = await _db.RefreshTokens().IssueAsync(_alice);

        using var context = _db.CreateContext();
        var stored = Assert.Single(context.RefreshTokens);
        Assert.NotEqual(issued.Token, stored.TokenHash);
        Assert.DoesNotContain(issued.Token, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
    }

    [Fact]
    public async Task Using_a_replaced_token_again_revokes_every_token_of_that_login()
    {
        var first = await _db.RefreshTokens().IssueAsync(_alice);
        var second = (await _db.RefreshTokens().RotateAsync(first.Token)).Token!;
        _db.Time.Advance(TimeSpan.FromMinutes(1));

        var reuse = await _db.RefreshTokens().RotateAsync(first.Token);

        Assert.Equal(RefreshStatus.Reused, reuse.Status);
        Assert.Null(reuse.Token);
        // The thief's copy and the real user's newest token are both dead now.
        Assert.Equal(RefreshStatus.Invalid, (await _db.RefreshTokens().RotateAsync(second.Token)).Status);
    }

    [Fact]
    public async Task A_reuse_only_revokes_its_own_login()
    {
        var phone = await _db.RefreshTokens().IssueAsync(_alice);
        var laptop = await _db.RefreshTokens().IssueAsync(_alice);
        await _db.RefreshTokens().RotateAsync(phone.Token);
        _db.Time.Advance(TimeSpan.FromMinutes(1));

        await _db.RefreshTokens().RotateAsync(phone.Token);

        Assert.Equal(RefreshStatus.Rotated, (await _db.RefreshTokens().RotateAsync(laptop.Token)).Status);
    }

    // Two tabs refreshing at once, or a reply lost on the way back, must not sign the user out.
    [Fact]
    public async Task A_token_replaced_a_moment_ago_still_works_once_more_without_revoking()
    {
        var first = await _db.RefreshTokens().IssueAsync(_alice);
        var second = (await _db.RefreshTokens().RotateAsync(first.Token)).Token!;
        _db.Time.Advance(TimeSpan.FromSeconds(5));

        var again = await _db.RefreshTokens().RotateAsync(first.Token);

        Assert.Equal(RefreshStatus.Rotated, again.Status);
        Assert.Equal(RefreshStatus.Rotated, (await _db.RefreshTokens().RotateAsync(second.Token)).Status);
        Assert.Equal(RefreshStatus.Rotated, (await _db.RefreshTokens().RotateAsync(again.Token!.Token)).Status);
    }

    [Fact]
    public async Task Without_a_grace_period_any_second_use_is_a_reuse()
    {
        var strict = new AuthTokenSettings { ReuseGrace = TimeSpan.Zero };
        var first = await _db.RefreshTokens(strict).IssueAsync(_alice);
        await _db.RefreshTokens(strict).RotateAsync(first.Token);
        _db.Time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(RefreshStatus.Reused, (await _db.RefreshTokens(strict).RotateAsync(first.Token)).Status);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        var issued = await _db.RefreshTokens(new AuthTokenSettings { RefreshTokenLifetime = TimeSpan.FromDays(1) }).IssueAsync(_alice);
        _db.Time.Advance(TimeSpan.FromDays(1));

        Assert.Equal(RefreshStatus.Invalid, (await _db.RefreshTokens().RotateAsync(issued.Token)).Status);
    }

    [Fact]
    public async Task An_unknown_token_is_refused()
    {
        Assert.Equal(RefreshStatus.Invalid, (await _db.RefreshTokens().RotateAsync("not-a-token")).Status);
    }

    [Fact]
    public async Task Logging_out_revokes_the_whole_login()
    {
        var first = await _db.RefreshTokens().IssueAsync(_alice);
        var second = (await _db.RefreshTokens().RotateAsync(first.Token)).Token!;

        await _db.RefreshTokens().RevokeAsync(first.Token);

        Assert.Equal(RefreshStatus.Invalid, (await _db.RefreshTokens().RotateAsync(second.Token)).Status);
    }

    [Fact]
    public async Task Logging_out_with_an_unknown_token_does_nothing()
    {
        var issued = await _db.RefreshTokens().IssueAsync(_alice);

        await _db.RefreshTokens().RevokeAsync("not-a-token");

        Assert.Equal(RefreshStatus.Rotated, (await _db.RefreshTokens().RotateAsync(issued.Token)).Status);
    }

    [Fact]
    public async Task Cleanup_deletes_only_expired_tokens()
    {
        var shortLived = new AuthTokenSettings { RefreshTokenLifetime = TimeSpan.FromDays(1) };
        await _db.RefreshTokens(shortLived).IssueAsync(_alice);
        _db.Time.Advance(TimeSpan.FromHours(12));
        var fresh = await _db.RefreshTokens(shortLived).IssueAsync(_alice);
        _db.Time.Advance(TimeSpan.FromHours(13));

        var deleted = await _db.RefreshTokens().DeleteExpiredAsync();

        Assert.Equal(1, deleted);
        Assert.Equal(RefreshStatus.Rotated, (await _db.RefreshTokens().RotateAsync(fresh.Token)).Status);
    }

    [Fact]
    public async Task Deleting_the_user_deletes_their_tokens()
    {
        await _db.RefreshTokens().IssueAsync(_alice);

        using (var context = _db.CreateContext())
        {
            context.Users.Remove(context.Users.Single(u => u.Id == _alice));
            context.SaveChanges();
        }

        using var check = _db.CreateContext();
        Assert.Empty(check.RefreshTokens);
    }
}
