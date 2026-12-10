using System.Text;
using RosterSensei.Api.Auth;

namespace RosterSensei.Api.Hosting;

// Settings that are fine on a laptop but unsafe on a server. In Production the API refuses to start with any
// of them, listing every problem at once.
public static class ProductionConfigChecks
{
    public static IReadOnlyList<string> Problems(IConfiguration configuration)
    {
        var problems = new List<string>();

        var jwtKey = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
            problems.Add("Jwt:Key is missing or shorter than 32 bytes.");

        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.All(string.IsNullOrWhiteSpace))
            problems.Add("Cors:AllowedOrigins is empty: no frontend could call the API.");
        foreach (var origin in origins.Where(o => !string.IsNullOrWhiteSpace(o)))
        {
            if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.AbsolutePath != "/")
                problems.Add($"Cors:AllowedOrigins has '{origin}', which is not an https origin like https://app.example.com.");
        }

        var proxySecret = configuration["TrustedProxy:Secret"];
        if (!string.IsNullOrWhiteSpace(proxySecret) && Encoding.UTF8.GetByteCount(proxySecret) < 32)
            problems.Add("TrustedProxy:Secret is shorter than 32 bytes.");

        if (configuration.GetValue<bool>("MasterTester:Enabled"))
            problems.Add("MasterTester:Enabled is true: the test data tools must stay off in Production.");

        try
        {
            RefreshTokenCookie.ParseSameSite(configuration["RefreshTokens:CookieSameSite"]);
        }
        catch (InvalidOperationException ex)
        {
            problems.Add(ex.Message);
        }

        return problems;
    }

    public static void ThrowIfUnsafe(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!environment.IsProduction())
            return;

        var problems = Problems(configuration);
        if (problems.Count > 0)
            throw new InvalidOperationException("Unsafe configuration for Production:" + Environment.NewLine + "- " + string.Join(Environment.NewLine + "- ", problems));
    }
}
