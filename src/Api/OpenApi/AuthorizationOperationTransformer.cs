using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OrderManagement.Api.Security;

namespace OrderManagement.Api.OpenApi;

/// <summary>Marks protected operations and states the permission each one needs.</summary>
internal sealed class AuthorizationOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            return Task.CompletedTask;
        }

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(BearerSecurityDocumentTransformer.SchemeName, context.Document)] = [],
        });

        if (metadata.OfType<RequiredPermissionMetadata>().FirstOrDefault() is { } required)
        {
            operation.Description = $"{operation.Description}\n\nRequires permission `{required.Permission}`.".Trim();
        }

        return Task.CompletedTask;
    }
}
