using System.Text.Json.Serialization;
using FluentValidation;
using OrderManagement.Api.BackgroundJobs;
using OrderManagement.Api.Cli;
using OrderManagement.Api.Endpoints;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Health;
using OrderManagement.Api.Middleware;
using OrderManagement.Api.OpenApi;
using OrderManagement.Api.Security;
using OrderManagement.Common.Infrastructure;
using OrderManagement.Contracts.Common;
using OrderManagement.Database;
using OrderManagement.Identity.Infrastructure;
using OrderManagement.Orders.Infrastructure;
using OrderManagement.Products.Infrastructure;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

// Logging: structured, configured from appsettings, enriched with whatever is pushed to the log context.
builder.Services.AddSerilog(
    (services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext(),
    preserveStaticLogger: true);

// Errors: one ProblemDetails shape for everything, whether thrown by us or produced by the framework.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = Problems.Customize);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Unreadable bodies surface as exceptions in every environment, so they get the same error shape.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

builder.Services.AddValidatorsFromAssemblyContaining<ContractsAssembly>(includeInternalTypes: true);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ExpiredDataCleanupService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<ExpiredDataCleanupService>());
builder.Services.AddDatabase(builder.Configuration)
    .AddCommonModule()
    .AddIdentityModule()
    .AddProductsModule()
    .AddOrdersModule();
builder.Services.AddApiSecurity(builder.Configuration);

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres", tags: [HealthEndpoints.ReadyTag]);
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Order Management API";
        document.Info.Version = "v1";
        document.Info.Description = "Orders, stock and status changes that stay correct under concurrent requests.";
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<BearerSecurityDocumentTransformer>();
    options.AddOperationTransformer<HeaderOperationTransformer>();
    options.AddOperationTransformer<AuthorizationOperationTransformer>();
});

var app = builder.Build();

// Order matters: the correlation ID must exist before anything logs or fails.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseSerilogRequestLogging(options =>
{
    // Without this the middleware writes to the static logger, which this app deliberately leaves unset.
    options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
    options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";
    options.GetLevel = (context, _, exception) => (exception, context.Response.StatusCode) switch
    {
        (not null, _) or (_, >= StatusCodes.Status500InternalServerError) => LogEventLevel.Error,
        _ when context.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal) => LogEventLevel.Verbose,
        (_, >= StatusCodes.Status400BadRequest) => LogEventLevel.Warning,
        _ => LogEventLevel.Information,
    };

    // Never the Authorization header, cookies or the body: only what is needed to find the request again.
    options.EnrichDiagnosticContext = (diagnostics, context) =>
    {
        diagnostics.Set("CorrelationId", CorrelationIdMiddleware.Get(context));
        diagnostics.Set("TraceId", System.Diagnostics.Activity.Current?.TraceId.ToString());
        diagnostics.Set("ClientIp", context.Connection.RemoteIpAddress?.ToString());
        diagnostics.Set("UserAgent", context.Request.Headers.UserAgent.ToString());
        diagnostics.Set("UserId", context.User.FindFirst(OrderManagement.Identity.Application.Auth.Tokens.JwtClaims.Subject)?.Value);
        if (context.Request.Headers.TryGetValue("Idempotency-Key", out var idempotencyKey))
        {
            diagnostics.Set("IdempotencyKey", idempotencyKey.ToString());
        }
    };
});
app.UseExceptionHandler();
app.UseStatusCodePages();

var apiDocsEnabled = app.Configuration.GetValue<bool>("ApiDocs:Enabled");
if (apiDocsEnabled)
{
    // Before authorization: the UI itself is public, the operations it calls are not.
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Order Management v1"));
}

// The browser UI is static files under /app, served before authentication: the files are public, the API is not.
app.UseBlazorFrameworkFiles("/app");
app.UseStaticFiles();

// Assets of referenced libraries are published at /_content, but the UI asks for them relative to /app/.
app.UseStaticFiles("/app");

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (apiDocsEnabled)
{
    app.MapOpenApi().AllowAnonymous();
}

app.MapHealthEndpoints();
app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapRoleEndpoints();
app.MapProductEndpoints();
app.MapOrderEndpoints();

// Only /app/* falls back to the UI, so an unknown API path is still a 404 problem response.
app.MapGet("/", () => Results.Redirect("/app/")).AllowAnonymous().ExcludeFromDescription();
app.MapFallbackToFile("/app/{*path:nonfile}", "app/index.html").AllowAnonymous();

if (AccountCommands.IsCommand(args))
{
    return await AccountCommands.RunAsync(app.Services, app.Configuration, args);
}

await app.RunAsync();
return 0;

/// <summary>Entry point, exposed so integration tests can host the real application.</summary>
public partial class Program;
