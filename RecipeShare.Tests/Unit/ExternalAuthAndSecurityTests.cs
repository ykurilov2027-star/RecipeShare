using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using RecipeShare.Application.Options;
using RecipeShare.Domain.Exceptions;
using RecipeShare.Infrastructure.Authentication;
using Xunit;

namespace RecipeShare.Tests.Unit;

public sealed class ExternalAuthAndSecurityTests
{
    [Fact]
    public async Task OAuthProviderClient_HandlesGoogleUserInfo_AndGitHubEmailsFallback()
    {
        var googleHandler = new StubHttpHandler(request =>
        {
            if (request.RequestUri!.AbsoluteUri == "https://oauth.test/token")
            {
                return JsonResponse("""{"access_token":"tok-google"}""");
            }

            if (request.RequestUri.AbsoluteUri == "https://oauth.test/userinfo")
            {
                return JsonResponse("""{"sub":"g-123","email":"Chef@Example.com","email_verified":true,"name":"Chef Google"}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var client = new OAuthProviderClient(new HttpClient(googleHandler), NullLogger<OAuthProviderClient>.Instance);
        var profile = await client.ExchangeCodeAsync(
            new OAuthProviderOptions
            {
                Enabled = true,
                ClientId = "cid",
                ClientSecret = "csec",
                AuthorizationEndpoint = "https://oauth.test/auth",
                TokenEndpoint = "https://oauth.test/token",
                UserInfoEndpoint = "https://oauth.test/userinfo"
            },
            "code-1",
            "https://localhost/cb",
            "verifier-1");

        Assert.Equal("g-123", profile.ProviderUserId);
        Assert.Equal("Chef@Example.com", profile.Email);
        Assert.True(profile.EmailVerified);
        Assert.Equal("Chef Google", profile.DisplayName);

        var githubHandler = new StubHttpHandler(request =>
        {
            if (request.RequestUri!.AbsoluteUri == "https://github.test/token")
            {
                return JsonResponse("""{"access_token":"tok-gh"}""");
            }

            if (request.RequestUri.AbsoluteUri == "https://github.test/user")
            {
                return JsonResponse("""{"id":98765,"login":"octochef","email":null}""");
            }

            if (request.RequestUri.AbsoluteUri == "https://github.test/emails")
            {
                return JsonResponse("""[{"email":"alt@example.com","primary":false,"verified":true},{"email":"primary@example.com","primary":true,"verified":true}]""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var ghClient = new OAuthProviderClient(new HttpClient(githubHandler), NullLogger<OAuthProviderClient>.Instance);
        var ghProfile = await ghClient.ExchangeCodeAsync(
            new OAuthProviderOptions
            {
                Enabled = true,
                ClientId = "cid",
                ClientSecret = "csec",
                AuthorizationEndpoint = "https://github.test/auth",
                TokenEndpoint = "https://github.test/token",
                UserInfoEndpoint = "https://github.test/user",
                EmailsEndpoint = "https://github.test/emails"
            },
            "code-2",
            "https://localhost/cb",
            "verifier-2");

        Assert.Equal("98765", ghProfile.ProviderUserId);
        Assert.Equal("primary@example.com", ghProfile.Email);
        Assert.True(ghProfile.EmailVerified);
        Assert.Equal("octochef", ghProfile.DisplayName);
    }

    [Fact]
    public async Task OAuthProviderClient_ThrowsInvalidCredentials_OnProviderErrorsOrNetworkFailures()
    {
        var failingTokenClient = new OAuthProviderClient(
            new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway))),
            NullLogger<OAuthProviderClient>.Instance);

        var settings = new OAuthProviderOptions
        {
            Enabled = true,
            ClientId = "cid",
            ClientSecret = "csec",
            AuthorizationEndpoint = "https://oauth.test/auth",
            TokenEndpoint = "https://oauth.test/token",
            UserInfoEndpoint = "https://oauth.test/userinfo"
        };

        await Assert.ThrowsAsync<InvalidCredentialsException>(() =>
            failingTokenClient.ExchangeCodeAsync(settings, "c", "https://localhost/cb", "v"));

        var networkFailureClient = new OAuthProviderClient(
            new HttpClient(new StubHttpHandler(_ => throw new HttpRequestException("down"))),
            NullLogger<OAuthProviderClient>.Instance);

        await Assert.ThrowsAsync<InvalidCredentialsException>(() =>
            networkFailureClient.ExchangeCodeAsync(settings, "c", "https://localhost/cb", "v"));

        var missingTokenClient = new OAuthProviderClient(
            new HttpClient(new StubHttpHandler(_ => JsonResponse("{}"))),
            NullLogger<OAuthProviderClient>.Instance);

        await Assert.ThrowsAsync<InvalidCredentialsException>(() =>
            missingTokenClient.ExchangeCodeAsync(settings, "c", "https://localhost/cb", "v"));
    }

    [Fact]
    public void CreateSigningKey_GeneratesDistinctDeterministicKeyIds()
    {
        var keyA1 = JwtTokenService.CreateSigningKey("first-secret-value-at-least-32-bytes");
        var keyA2 = JwtTokenService.CreateSigningKey("first-secret-value-at-least-32-bytes");
        var keyB = JwtTokenService.CreateSigningKey("second-secret-value-at-least-32-bytes");

        Assert.Equal(keyA1.KeyId, keyA2.KeyId);
        Assert.NotEqual(keyA1.KeyId, keyB.KeyId);
        Assert.Equal(16, keyA1.KeyId.Length);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }
}
