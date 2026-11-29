using System.Globalization;
using Microsoft.AspNetCore.Mvc;

namespace RosterSensei.Api.Middleware;

// The ProblemDetails body the exception handler, the rate limiter and the login lockout all answer with.
// It carries the request's correlation ID, so a user can quote it and the logs can be searched for it.
public static class ProblemResponses
{
    public static ProblemDetails Create(HttpContext context, int status, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Title = title,
            Detail = detail,
            Status = status,
            Instance = context.Request.Path
        };
        problem.Extensions["correlationId"] = context.TraceIdentifier;
        return problem;
    }

    public static ProblemDetails TooManyRequests(HttpContext context, TimeSpan? retryAfter, string reason = "Too many attempts.")
    {
        var seconds = retryAfter.HasValue ? Math.Max(1, (int)Math.Ceiling(retryAfter.Value.TotalSeconds)) : (int?)null;
        if (seconds.HasValue)
            context.Response.Headers.RetryAfter = seconds.Value.ToString(CultureInfo.InvariantCulture);

        return Create(context, StatusCodes.Status429TooManyRequests, "Too many requests.",
            $"{reason} Try again in {Wait(seconds)}.");
    }

    private static string Wait(int? seconds) => seconds switch
    {
        null => "a moment",
        1 => "1 second",
        < 60 => $"{seconds} seconds",
        < 120 => "1 minute",
        _ => $"{(int)Math.Ceiling(seconds.Value / 60.0)} minutes"
    };
}
