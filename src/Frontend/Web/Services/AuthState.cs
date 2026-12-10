using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrderManagement.Contracts.Auth;

namespace OrderManagement.Web.Services;

/// <summary>
/// Who is signed in. The access token lives only in this object's memory, never in browser storage; the
/// refresh token is an HttpOnly cookie that script cannot read. After a page reload the session is
/// restored by asking the server for a new access token with that cookie.
/// </summary>
public sealed class AuthState(HttpClient http)
{
    private Task<bool>? _refreshing;

    public event EventHandler? Changed;

    public string? AccessToken { get; private set; }

    public CurrentUserResponse? User { get; private set; }

    /// <summary>False until the first attempt to restore the session has finished.</summary>
    public bool IsRestored { get; private set; }

    /// <summary>For showing or hiding things only. The server decides what is actually allowed.</summary>
    public bool Has(string permission) => User?.Permissions.Contains(permission, StringComparer.Ordinal) == true;

    public async Task<ApiError?> LoginAsync(string email, string password)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("auth/login", new LoginRequest(email, password, UseCookie: true));
            if (!response.IsSuccessStatusCode)
            {
                return await ApiError.ReadAsync(response);
            }

            Accept(await response.Content.ReadFromJsonAsync<AuthResponse>(JsonSerializerOptions.Web));
            return null;
        }
        catch (HttpRequestException)
        {
            return ApiError.Network;
        }
    }

    /// <summary>
    /// Gets a new access token. Callers that arrive while a refresh is under way share it: a refresh token
    /// works once, so two parallel refreshes would invalidate each other.
    /// </summary>
    public Task<bool> RefreshAsync() => _refreshing ??= RefreshCoreAsync();

    public async Task LogoutAsync(bool everywhere = false)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, everywhere ? "auth/logout-all" : "auth/logout");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
            using var response = await http.SendAsync(request);
        }
        catch (HttpRequestException)
        {
            // Signing out locally still makes sense when the server cannot be reached.
        }

        Accept(null);
    }

    private async Task<bool> RefreshCoreAsync()
    {
        try
        {
            using var response = await http.PostAsJsonAsync("auth/refresh", new RefreshRequest(RefreshToken: null));
            Accept(response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<AuthResponse>(JsonSerializerOptions.Web) : null);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        finally
        {
            _refreshing = null;
            IsRestored = true;
        }
    }

    private void Accept(AuthResponse? session)
    {
        AccessToken = session?.AccessToken;
        User = session?.User;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
