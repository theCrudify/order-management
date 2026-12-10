using Microsoft.AspNetCore.Diagnostics;

namespace OrderManagement.Api.ErrorHandling;

internal sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            LogClientAborted(httpContext.Request.Path);
            httpContext.Response.StatusCode = ExceptionProblemMapper.ClientClosedRequest;
            return true;
        }

        var descriptor = ExceptionProblemMapper.Map(exception, environment.IsDevelopment());
        if (descriptor.Status >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(exception, descriptor.Code);
        }
        else
        {
            LogRejected(descriptor.Status, descriptor.Code, descriptor.Detail);
        }

        if (descriptor.RetryAfter is { } retryAfter)
        {
            httpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        httpContext.Response.StatusCode = descriptor.Status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = Problems.Create(descriptor),
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception, responding with {ErrorCode}")]
    private partial void LogUnhandled(Exception exception, string errorCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request rejected with {StatusCode} {ErrorCode}: {Reason}")]
    private partial void LogRejected(int statusCode, string errorCode, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Client aborted the request to {RequestPath}")]
    private partial void LogClientAborted(PathString requestPath);
}
