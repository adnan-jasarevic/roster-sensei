using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Tests.Api;

// Data Protection keys are kept in the database, so a restarted or second instance can read what the
// first one protected, and none of them makes its own key ring on local disk.
public class DataProtectionKeyTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    [Fact]
    public void Keys_are_stored_in_the_database()
    {
        Protect(_api, "hello");

        using var scope = _api.Services.CreateScope();
        Assert.NotEmpty(scope.ServiceProvider.GetRequiredService<AppDbContext>().DataProtectionKeys);
    }

    [Fact]
    public void Another_instance_on_the_same_database_can_read_protected_data()
    {
        var protectedText = Protect(_api, "hello");

        using var restarted = new ApiFactory(shareDatabaseWith: _api);
        Assert.Equal("hello", Protector(restarted).Unprotect(protectedText));
    }

    [Fact]
    public void Two_instances_starting_together_end_up_with_keys_both_can_use()
    {
        using var second = new ApiFactory(shareDatabaseWith: _api);
        _ = _api.Server;
        _ = second.Server;

        // Both instances may create a key at the same moment; each must still read the other's data.
        var results = new string[2];
        Parallel.Invoke(
            () => results[0] = Protect(_api, "from first"),
            () => results[1] = Protect(second, "from second"));

        Assert.Equal("from second", Protector(_api).Unprotect(results[1]));
        Assert.Equal("from first", Protector(second).Unprotect(results[0]));
    }

    private static string Protect(ApiFactory api, string text) => Protector(api).Protect(text);

    private static IDataProtector Protector(ApiFactory api) =>
        api.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("tests");
}
