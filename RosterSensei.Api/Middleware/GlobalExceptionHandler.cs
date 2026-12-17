using Microsoft.AspNetCore.Diagnostics;

namespace RosterSensei.Api.Middleware;

public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    private static string SanitizeForLog(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Replace("\r", string.Empty).Replace("\n", string.Empty);
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // The client went away (closed the tab, switched team) and its read was cancelled. Nobody is
        // waiting for an answer, so don't log it as a server error or try to write a response.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug("Request {Path} was cancelled by the client.", SanitizeForLog(httpContext.Request.Path.Value));
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        // The request itself can't be read, e.g. its body is over the size limit. That's the caller's mistake.
        if (exception is BadHttpRequestException badRequest)
        {
            _logger.LogInformation("Request {Path} was refused: {Message}",
                SanitizeForLog(httpContext.Request.Path.Value), badRequest.Message);

            httpContext.Response.StatusCode = badRequest.StatusCode;
            await httpContext.Response.WriteAsJsonAsync(badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? ProblemResponses.Create(httpContext, badRequest.StatusCode, "Request too large.", "The request is larger than the server accepts.")
                : ProblemResponses.Create(httpContext, badRequest.StatusCode, "Bad request.", "The request could not be read."), cancellationToken);
            return true;
        }

        _logger.LogError(exception, "A critical error occurred: {Message}", exception.Message);

        var problemDetails = ProblemResponses.Create(httpContext, StatusCodes.Status500InternalServerError,
            "An internal server error occurred.",
            "Something went wrong processing your request. Please try again.");

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

        return true;
    }
}
