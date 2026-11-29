namespace RosterSensei.Api.Middleware;

// Security headers on every response. The API only returns JSON, so its CSP allows nothing at all; Swagger UI
// (Development only) gets the scripts, styles and images it needs from its own origin.
// Added when the response starts, so error responses written after a reset get them too.
public sealed class SecurityHeadersMiddleware
{
    public const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    public const string SwaggerPolicy = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";

    private readonly RequestDelegate _next;
    private readonly bool _swaggerEnabled;

    public SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment environment)
    {
        _next = next;
        _swaggerEnabled = environment.IsDevelopment();
    }

    public static string PolicyFor(PathString path, bool swaggerEnabled) =>
        swaggerEnabled && path.StartsWithSegments("/swagger") ? SwaggerPolicy : ApiPolicy;

    public Task InvokeAsync(HttpContext context)
    {
        var policy = PolicyFor(context.Request.Path, _swaggerEnabled);
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers.ContentSecurityPolicy = policy;
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            return Task.CompletedTask;
        });
        return _next(context);
    }
}
