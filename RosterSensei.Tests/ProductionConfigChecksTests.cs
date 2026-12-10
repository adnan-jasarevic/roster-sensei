using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using RosterSensei.Api.Hosting;

namespace RosterSensei.Tests;

// The settings the API refuses to start with in Production.
public class ProductionConfigChecksTests
{
    private const string GoodKey = "a-signing-key-that-is-long-enough-for-hs256";

    private static IConfiguration Config(params (string Key, string? Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = GoodKey,
            ["Cors:AllowedOrigins:0"] = "https://app.example.com",
            ["MasterTester:Enabled"] = "false",
        };
        foreach (var (key, value) in overrides)
            values[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void A_safe_configuration_has_no_problems()
    {
        Assert.Empty(ProductionConfigChecks.Problems(Config()));
    }

    [Fact]
    public void A_short_proxy_secret_is_refused()
    {
        Assert.Contains(ProductionConfigChecks.Problems(Config(("TrustedProxy:Secret", "short"))), p => p.Contains("TrustedProxy:Secret"));
        Assert.Empty(ProductionConfigChecks.Problems(Config(("TrustedProxy:Secret", new string('x', 32)))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too-short")]
    public void A_missing_or_short_jwt_key_is_refused(string? key)
    {
        Assert.Contains(ProductionConfigChecks.Problems(Config(("Jwt:Key", key))), p => p.Contains("Jwt:Key"));
    }

    [Fact]
    public void Empty_cors_origins_are_refused()
    {
        Assert.Contains(ProductionConfigChecks.Problems(Config(("Cors:AllowedOrigins:0", null))), p => p.Contains("Cors:AllowedOrigins is empty"));
    }

    [Theory]
    [InlineData("http://app.example.com")]
    [InlineData("*")]
    [InlineData("https://app.example.com/some/path")]
    public void An_origin_that_is_not_an_https_origin_is_refused(string origin)
    {
        Assert.Contains(ProductionConfigChecks.Problems(Config(("Cors:AllowedOrigins:0", origin))), p => p.Contains(origin));
    }

    [Fact]
    public void The_master_tester_tools_must_be_off()
    {
        Assert.Contains(ProductionConfigChecks.Problems(Config(("MasterTester:Enabled", "true"))), p => p.Contains("MasterTester:Enabled"));
    }

    [Fact]
    public void An_unknown_cookie_same_site_mode_is_refused()
    {
        Assert.Contains(ProductionConfigChecks.Problems(Config(("RefreshTokens:CookieSameSite", "sometimes"))), p => p.Contains("CookieSameSite"));
    }

    [Fact]
    public void Every_problem_is_listed_at_once()
    {
        var problems = ProductionConfigChecks.Problems(Config(("Jwt:Key", ""), ("Cors:AllowedOrigins:0", null), ("MasterTester:Enabled", "true")));

        Assert.Equal(3, problems.Count);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Outside_production_nothing_is_checked(string environment)
    {
        ProductionConfigChecks.ThrowIfUnsafe(Config(("MasterTester:Enabled", "true")), new Environment(environment));
    }

    [Fact]
    public void In_production_an_unsafe_configuration_stops_the_start()
    {
        Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigChecks.ThrowIfUnsafe(Config(("MasterTester:Enabled", "true")), new Environment(Environments.Production)));
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "RosterSensei.Api";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
