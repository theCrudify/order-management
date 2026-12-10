using System.Diagnostics;
using System.Text.RegularExpressions;
using Serilog.Context;

namespace OrderManagement.Api.Middleware;

/// <summary>
/// Gives every request one ID that appears in the response header, in every log line written while
/// handling it, and in every error body. A caller-supplied ID is reused so a trace can span systems.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";
    private const string ItemKey = "CorrelationId";

    public static string? Get(HttpContext context) => context.Items[ItemKey] as string;

    public async Task InvokeAsync(HttpContext context)
    {
        var supplied = context.Request.Headers[HeaderName].ToString();
        var correlationId = ValidId().IsMatch(supplied) ? supplied : Guid.NewGuid().ToString("N");

        context.Items[ItemKey] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        // The exception handler clears response headers before writing an error, so set it again at the last moment.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });
        Activity.Current?.SetTag("correlation.id", correlationId);

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    // Anything else is replaced: the value ends up in logs and headers, so it must stay short and plain.
    [GeneratedRegex(@"^[A-Za-z0-9\-_.]{1,64}$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex ValidId();
}
