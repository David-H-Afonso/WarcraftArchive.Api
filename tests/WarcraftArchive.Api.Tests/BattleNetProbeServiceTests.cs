using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Infrastructure.ExternalServices;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class BattleNetProbeServiceTests
{
    private const string RedirectUri = "https://localhost:7220/api/integrations/battlenet/callback";

    [Fact]
    public void AuthorizationUrl_UsesExactConfiguredRedirectAndScopes()
    {
        var service = CreateService(new ProbeHandler());

        var uri = new Uri(service.CreateAuthorizationUrl());
        var query = QueryHelpers.ParseQuery(uri.Query);

        Assert.Equal("https", uri.Scheme);
        Assert.Equal("oauth.battle.net", uri.Host);
        Assert.Equal("/authorize", uri.AbsolutePath);
        Assert.Equal("code", query["response_type"].ToString());
        Assert.Equal("test-client", query["client_id"].ToString());
        Assert.Equal(RedirectUri, query["redirect_uri"].ToString());
        Assert.Equal("openid wow.profile", query["scope"].ToString());
        Assert.True(query["state"].ToString().Length >= 40);
    }

    [Fact]
    public async Task Completion_RejectsInvalidExpiredAndReusedStateWithoutCallingProvider()
    {
        var handler = new ProbeHandler();
        var timeProvider = new MutableTimeProvider(DateTimeOffset.UtcNow);
        var store = new BattleNetProbeStateStore(timeProvider);
        var service = CreateService(handler, store);

        var invalid = await service.CompleteAsync("code", "unknown-state");
        Assert.Equal("invalid_state", invalid.Error);
        Assert.Equal(0, handler.RequestCount);

        var expiringState = GetState(service.CreateAuthorizationUrl());
        timeProvider.Advance(TimeSpan.FromMinutes(11));
        var expired = await service.CompleteAsync("code", expiringState);
        Assert.Equal("invalid_state", expired.Error);
        Assert.Equal(0, handler.RequestCount);

        var validState = GetState(service.CreateAuthorizationUrl());
        var first = await service.CompleteAsync("code", validState);
        var reused = await service.CompleteAsync("code", validState);

        Assert.NotNull(first.Summary);
        Assert.Equal("invalid_state", reused.Error);
        Assert.Equal(12, handler.RequestCount);
    }

    [Fact]
    public async Task Completion_ExchangesCodeAndReturnsOnlySanitizedCounts()
    {
        var handler = new ProbeHandler();
        var service = CreateService(handler);
        var state = GetState(service.CreateAuthorizationUrl());

        var result = await service.CompleteAsync("one-time-code", state);

        var summary = Assert.IsType<WarcraftArchive.Api.Contracts.BattleNetProbeSummary>(result.Summary);
        Assert.Null(result.Error);
        Assert.True(summary.IdentityReceived);
        Assert.False(summary.RefreshTokenReturned);
        Assert.Equal(86_399, summary.AccessTokenExpiresIn);
        Assert.Equal(1, summary.AccountCount);
        Assert.Equal(2, summary.CharacterCount);
        Assert.Equal(2, summary.Resources["mounts"].ItemCount);
        Assert.Equal("not_available", summary.Resources["decor"].Status);
        Assert.Equal(2, summary.Resources["reputations"].ItemCount);
        Assert.Equal(2, summary.Resources["achievements"].ItemCount);
        Assert.Equal("ok", summary.Resources["protected_character"].Status);
        Assert.DoesNotContain("TestBattleTag", summary.ToString());
        Assert.DoesNotContain("CharacterOne", summary.ToString());
        Assert.DoesNotContain("access-token", summary.ToString());
        Assert.True(handler.TokenRequestWasServerSide);
        Assert.True(handler.RedirectWasExact);
        Assert.Same(summary, service.GetLastSummary());
    }

    private static BattleNetProbeService CreateService(
        ProbeHandler handler,
        BattleNetProbeStateStore? store = null)
    {
        var settings = Options.Create(new BattleNetSettings
        {
            ClientId = "test-client",
            ClientSecret = "test-secret",
            RedirectUri = RedirectUri,
            Region = "eu",
            Locale = "es_ES",
        });
        store ??= new BattleNetProbeStateStore(TimeProvider.System);
        return new BattleNetProbeService(new HttpClient(handler), settings, store);
    }

    private static string GetState(string authorizationUrl)
    {
        var query = QueryHelpers.ParseQuery(new Uri(authorizationUrl).Query);
        return query["state"].ToString();
    }

    private sealed class ProbeHandler : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public bool TokenRequestWasServerSide { get; private set; }
        public bool RedirectWasExact { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            var path = request.RequestUri!.AbsolutePath;

            if (path == "/token")
            {
                TokenRequestWasServerSide = request.Headers.Authorization?.Scheme == "Basic";
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                RedirectWasExact = body.Contains(
                    "redirect_uri=https%3A%2F%2Flocalhost%3A7220%2Fapi%2Fintegrations%2Fbattlenet%2Fcallback",
                    StringComparison.Ordinal);
                return Json("""
                    {"access_token":"access-token","token_type":"bearer","expires_in":86399}
                    """);
            }

            if (path == "/userinfo")
                return Json("""{"sub":"123","battletag":"TestBattleTag"}""");

            if (path == "/profile/user/wow")
            {
                return Json("""
                    {"wow_accounts":[{"characters":[
                      {"character":{"href":"https://eu.api.blizzard.com/profile/wow/character/test-realm/characterone?namespace=profile-eu"},"protected_character":{"href":"https://eu.api.blizzard.com/profile/user/wow/protected-character/1-2?namespace=profile-eu"},"name":"CharacterOne","realm":{"slug":"test-realm"}},
                      {"character":{"href":"https://eu.api.blizzard.com/profile/wow/character/test-realm/charactertwo?namespace=profile-eu"},"name":"CharacterTwo","realm":{"slug":"test-realm"}}
                    ]}]}
                    """);
            }

            if (path.StartsWith("/profile/user/wow/protected-character/", StringComparison.Ordinal))
                return Json("""{"id":2,"protected":true}""");

            if (path.EndsWith("/decor", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            var property = path[(path.LastIndexOf('/') + 1)..];
            return Json($$"""{"{{property}}":[{},{}]}""");
        }

        private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json"),
        };
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
}
