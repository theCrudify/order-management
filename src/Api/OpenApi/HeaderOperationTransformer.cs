using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OrderManagement.Api.Middleware;

namespace OrderManagement.Api.OpenApi;

/// <summary>Makes the request headers the API understands visible (and fillable) in the OpenAPI document.</summary>
internal sealed class HeaderOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        operation.Parameters ??= [];

        if (metadata.OfType<IdempotencyKeyHeaderMetadata>().FirstOrDefault() is { } idempotency)
        {
            operation.Parameters.Add(Header(
                "Idempotency-Key", idempotency.Required, "Unique key per logical request (a UUID is recommended). Retrying with the same key returns the first result instead of repeating the action."));
        }

        if (metadata.OfType<IfMatchHeaderMetadata>().Any())
        {
            operation.Parameters.Add(Header("If-Match", required: false, "ETag of the version you last read. The request is rejected with 409 if the resource changed since."));
        }

        operation.Parameters.Add(Header(CorrelationIdMiddleware.HeaderName, required: false, "Optional ID to trace this request through the logs. Generated when omitted."));
        return Task.CompletedTask;
    }

    private static OpenApiParameter Header(string name, bool required, string description) => new()
    {
        Name = name,
        In = ParameterLocation.Header,
        Required = required,
        Description = description,
        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
    };
}
