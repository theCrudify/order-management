using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace OrderManagement.Web.Services;

/// <summary>
/// The one place that talks to the API: adds the access token and a correlation ID, renews an expired
/// token once, repeats a request that is safe to repeat, and turns error answers into <see cref="ApiError"/>.
/// </summary>
public sealed class ApiClient(HttpClient http, AuthState auth, NavigationManager navigation)
{
    private const int MaxRetries = 2;

    public Task<ApiResult<T>> GetAsync<T>(string path) => SendAsync<T>(HttpMethod.Get, path);

    /// <param name="idempotencyKey">
    /// Sent as <c>Idempotency-Key</c>. Pass the same key again when retrying the same action, so the server
    /// can tell a retry from a second action.
    /// </param>
    /// <param name="ifMatchVersion">Sent as <c>If-Match</c>: the change is refused if someone else changed the order first.</param>
    public async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string path, object? body = null, string? idempotencyKey = null, int? ifMatchVersion = null)
    {
        // Repeating is only harmless for reads and for writes the server can recognise by their key.
        var safeToRepeat = method == HttpMethod.Get || idempotencyKey is not null;
        var renewed = false;
        for (var attempt = 0; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = Build(method, path, body, idempotencyKey, ifMatchVersion);
                response = await http.SendAsync(request);
            }
            catch (HttpRequestException)
            {
                if (safeToRepeat && attempt < MaxRetries)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(300 * (attempt + 1)));
                    continue;
                }

                return new ApiResult<T>(default, ApiError.Network, Replayed: false);
            }

            using (response)
            {
                if (response.StatusCode >= HttpStatusCode.InternalServerError && safeToRepeat && attempt < MaxRetries)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(300 * (attempt + 1)));
                    continue;
                }

                if (response.StatusCode == HttpStatusCode.Unauthorized && !renewed)
                {
                    renewed = true;
                    if (await auth.RefreshAsync())
                    {
                        continue;
                    }

                    navigation.NavigateTo($"login?returnUrl={Uri.EscapeDataString(navigation.ToBaseRelativePath(navigation.Uri))}");
                }

                return await ReadAsync<T>(response);
            }
        }
    }

    private static async Task<ApiResult<T>> ReadAsync<T>(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            return new ApiResult<T>(default, await ApiError.ReadAsync(response), Replayed: false);
        }

        var hasBody = response.StatusCode != HttpStatusCode.NoContent && response.Content.Headers.ContentLength != 0;
        var value = hasBody ? await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web) : default;
        return new ApiResult<T>(value, Error: null, response.Headers.Contains("Idempotent-Replayed"));
    }

    private HttpRequestMessage Build(HttpMethod method, string path, object? body, string? idempotencyKey, int? ifMatchVersion)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Correlation-ID", Guid.NewGuid().ToString("N"));
        if (auth.AccessToken is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (ifMatchVersion is { } version)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonSerializerOptions.Web);
        }

        return request;
    }
}
