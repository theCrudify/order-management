using Microsoft.Extensions.Options;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Filters;
using OrderManagement.Api.Security;
using OrderManagement.Contracts.Auth;
using OrderManagement.Identity.Application.Auth;

namespace OrderManagement.Api.Endpoints;

public static class AuthEndpoints
{
    /// <summary>Refresh-token cookie for browser clients: never readable by scripts, only sent to <c>/auth</c>.</summary>
    public const string RefreshCookieName = "oms_rt";
    private const string RefreshCookiePath = "/auth";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth").WithTags("Auth").WithStandardProblems();

        group.MapPost("/login", LoginAsync).Anonymous().WithValidation<LoginRequest>()
            .Produces<AuthResponse>().ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status429TooManyRequests);
        group.MapPost("/register", RegisterAsync).Anonymous().WithValidation<RegisterRequest>()
            .Produces<AuthResponse>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost("/refresh", RefreshAsync).Anonymous()
            .Produces<AuthResponse>().ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPost("/reset-password", ResetPasswordAsync).Anonymous().WithValidation<ResetPasswordRequest>()
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPost("/activate", ActivateAsync).Anonymous().WithValidation<ActivateAccountRequest>()
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/logout", LogoutAsync).SignedIn().Produces(StatusCodes.Status204NoContent);
        group.MapPost("/logout-all", LogoutAllAsync).SignedIn().Produces(StatusCodes.Status204NoContent);
        group.MapGet("/me", (AuthService auth, CancellationToken ct) => auth.GetCurrentUserAsync(ct)).SignedIn().Produces<CurrentUserResponse>();
        group.MapGet("/sessions", (AuthService auth, CancellationToken ct) => auth.ListSessionsAsync(ct)).SignedIn().Produces<IReadOnlyList<SessionResponse>>();
        group.MapDelete("/sessions/{id:guid}", RevokeSessionAsync).SignedIn()
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/change-password", ChangePasswordAsync).SignedIn().WithValidation<ChangePasswordRequest>()
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return app;
    }

    private static RouteHandlerBuilder Anonymous(this RouteHandlerBuilder builder) =>
        builder.AllowAnonymous().RequireRateLimiting(SecurityServiceExtensions.AuthRateLimitPolicy);

    private static RouteHandlerBuilder SignedIn(this RouteHandlerBuilder builder) =>
        builder.RequireAuthorization().ProducesProblem(StatusCodes.Status401Unauthorized);

    private static async Task<IResult> LoginAsync(LoginRequest request, AuthService auth, HttpContext http, CancellationToken ct)
    {
        var response = await auth.LoginAsync(request, Client(http), ct);
        return Results.Ok(request.UseCookie ? MoveRefreshTokenToCookie(http, response) : response);
    }

    private static async Task<IResult> RegisterAsync(RegisterRequest request, AuthService auth, IOptions<AuthOptions> options, HttpContext http, CancellationToken ct)
    {
        if (!options.Value.AllowSelfRegistration)
        {
            return Problems.Result(new ProblemDescriptor(StatusCodes.Status404NotFound, HttpErrorCodes.NotFound, "Not found", "Self-registration is disabled."));
        }

        return Results.Created("/auth/me", await auth.RegisterAsync(request, Client(http), ct));
    }

    private static async Task<IResult> RefreshAsync(RefreshRequest? request, AuthService auth, HttpContext http, CancellationToken ct)
    {
        // Body first (API clients), then the cookie (browser). A cookie-based session keeps getting its token as a cookie.
        var fromCookie = string.IsNullOrWhiteSpace(request?.RefreshToken);
        var token = fromCookie ? http.Request.Cookies[RefreshCookieName] : request!.RefreshToken;
        var response = await auth.RefreshAsync(token, Client(http), ct);
        return Results.Ok(fromCookie ? MoveRefreshTokenToCookie(http, response) : response);
    }

    private static async Task<IResult> LogoutAsync(RefreshRequest? request, AuthService auth, HttpContext http, CancellationToken ct)
    {
        await auth.LogoutAsync(request?.RefreshToken ?? http.Request.Cookies[RefreshCookieName], ct);
        http.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { Path = RefreshCookiePath });
        return Results.NoContent();
    }

    private static async Task<IResult> LogoutAllAsync(AuthService auth, HttpContext http, CancellationToken ct)
    {
        await auth.LogoutAllAsync(ct);
        http.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { Path = RefreshCookiePath });
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeSessionAsync(Guid id, AuthService auth, CancellationToken ct)
    {
        await auth.RevokeSessionAsync(id, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePasswordAsync(ChangePasswordRequest request, AuthService auth, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(request, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ResetPasswordAsync(ResetPasswordRequest request, AuthService auth, CancellationToken ct)
    {
        await auth.ResetPasswordAsync(request, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ActivateAsync(ActivateAccountRequest request, AuthService auth, CancellationToken ct)
    {
        await auth.ActivateAsync(request, ct);
        return Results.NoContent();
    }

    private static ClientInfo Client(HttpContext http) =>
        new(http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString() is { Length: > 0 } agent ? agent : null);

    private static AuthResponse MoveRefreshTokenToCookie(HttpContext http, AuthResponse response)
    {
        http.Response.Cookies.Append(RefreshCookieName, response.RefreshToken!, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            Expires = response.RefreshExpiresAt,
        });
        return response with { RefreshToken = null };
    }
}
