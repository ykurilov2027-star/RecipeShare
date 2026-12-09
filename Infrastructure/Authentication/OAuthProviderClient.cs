using System.Net.Http.Headers;
using System.Text.Json;
using RecipeShare.Application.DTOs;
using RecipeShare.Application.Interfaces;
using RecipeShare.Application.Options;
using RecipeShare.Domain.Exceptions;

namespace RecipeShare.Infrastructure.Authentication;

public sealed class OAuthProviderClient(
    HttpClient httpClient,
    ILogger<OAuthProviderClient> logger) : IOAuthProviderClient
{
    public async Task<OAuthUserProfile> ExchangeCodeAsync(
        OAuthProviderOptions providerSettings,
        string code,
        string redirectUri,
        string codeVerifier,
        CancellationToken cancellationToken = default)
    {
        var accessToken = await RequestAccessTokenAsync(
            providerSettings,
            code,
            redirectUri,
            codeVerifier,
            cancellationToken);

        using var userRequest = CreateAuthorizedGet(providerSettings.UserInfoEndpoint, accessToken);
        using var userResponse = await SendAsync(userRequest, cancellationToken);
        if (!userResponse.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "OAuth userinfo endpoint returned status {StatusCode}.",
                (int)userResponse.StatusCode);
            throw new InvalidCredentialsException("External authentication failed.");
        }

        using var userDoc = await ParseJsonAsync(userResponse, cancellationToken);
        var root = userDoc.RootElement;

        var providerUserId = ExtractStringOrNumber(root, "sub")
            ?? ExtractStringOrNumber(root, "id");

        if (string.IsNullOrWhiteSpace(providerUserId))
        {
            throw new InvalidCredentialsException("External authentication profile did not include a user identifier.");
        }

        var displayName = ExtractString(root, "name") ?? ExtractString(root, "login");
        var email = ExtractString(root, "email");
        var emailVerified = TryExtractVerifiedFlag(root, "email_verified");

        if ((string.IsNullOrWhiteSpace(email) || !emailVerified) &&
            !string.IsNullOrWhiteSpace(providerSettings.EmailsEndpoint))
        {
            (email, emailVerified) = await FetchVerifiedEmailAsync(
                providerSettings.EmailsEndpoint,
                accessToken,
                cancellationToken);
        }

        return new OAuthUserProfile(
            providerUserId,
            email ?? string.Empty,
            emailVerified,
            displayName);
    }

    private async Task<string> RequestAccessTokenAsync(
        OAuthProviderOptions providerSettings,
        string code,
        string redirectUri,
        string codeVerifier,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, providerSettings.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["client_id"] = providerSettings.ClientId,
                ["client_secret"] = providerSettings.ClientSecret,
                ["code_verifier"] = codeVerifier
            })
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "OAuth token endpoint returned status {StatusCode}.",
                (int)response.StatusCode);
            throw new InvalidCredentialsException("External authorization code exchange failed.");
        }

        using var tokenDoc = await ParseJsonAsync(response, cancellationToken);
        var accessToken = ExtractString(tokenDoc.RootElement, "access_token");
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidCredentialsException("External authorization code exchange did not return an access token.");
        }

        return accessToken;
    }

    private async Task<(string? Email, bool Verified)> FetchVerifiedEmailAsync(
        string emailsEndpoint,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = CreateAuthorizedGet(emailsEndpoint, accessToken);
        using var response = await SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return (null, false);
        }

        using var doc = await ParseJsonAsync(response, cancellationToken);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return (null, false);
        }

        string? fallbackVerified = null;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var verified = TryExtractVerifiedFlag(item, "verified");
            var email = ExtractString(item, "email");
            if (!verified || string.IsNullOrWhiteSpace(email))
            {
                continue;
            }

            if (TryExtractVerifiedFlag(item, "primary"))
            {
                return (email, true);
            }

            fallbackVerified ??= email;
        }

        return fallbackVerified is not null ? (fallbackVerified, true) : (null, false);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await httpClient.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(exception, "External OAuth provider request failed.");
            throw new InvalidCredentialsException("External authentication provider is unavailable.");
        }
    }

    private static HttpRequestMessage CreateAuthorizedGet(string url, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("RecipeShare/1.0");
        return request;
    }

    private static async Task<JsonDocument> ParseJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new InvalidCredentialsException("External authentication provider returned invalid data.");
        }
    }

    private static string? ExtractString(JsonElement element, string property)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(property, out var value) &&
            value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }

    private static string? ExtractStringOrNumber(JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(property, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    private static bool TryExtractVerifiedFlag(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.True;
}
