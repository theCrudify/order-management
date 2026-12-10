using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.Middleware;

namespace OrderManagement.Api.ErrorHandling;

/// <summary>Builds error bodies. Every error response in the API goes through here, so they all look alike.</summary>
public static class Problems
{
    public static ProblemDetails Create(ProblemDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var problem = new ProblemDetails { Status = descriptor.Status, Title = descriptor.Title, Detail = descriptor.Detail };
        problem.Extensions["code"] = descriptor.Code;
        if (descriptor.Errors is not null)
        {
            problem.Extensions["errors"] = descriptor.Errors;
        }

        if (descriptor.Meta is not null)
        {
            problem.Extensions["meta"] = descriptor.Meta;
        }

        return problem;
    }

    public static IResult Result(ProblemDescriptor descriptor) => Results.Problem(Create(descriptor));

    /// <summary>Fields shared by all errors, including those the framework produces on its own (404 route, 405, ...).</summary>
    public static void Customize(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var problem = context.ProblemDetails;
        var status = problem.Status ?? context.HttpContext.Response.StatusCode;

        problem.Status = status;
        problem.Type = $"https://httpstatuses.io/{status}";
        problem.Instance ??= context.HttpContext.Request.Path;
        problem.Extensions.TryAdd("code", HttpErrorCodes.ForStatus(status));
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.Get(context.HttpContext);
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
    }
}
