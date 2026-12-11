// <copyright file="GraphServiceTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.v1
{
    using System.Net;
    using ccDiaryApi.Services;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Logging;
    using Moq;

    [TestClass]
    public class GraphServiceTest
    {
        [TestMethod]
        public async Task SendInvitationAsync_TenantIdMissing_ReturnsEmpty()
        {
            var config = BuildConfig(tenantId: null);
            var service = CreateService(config);
            var result = await service.SendInvitationAsync("test@example.com", "Test User", null);
            Assert.AreEqual(string.Empty, result);
        }

        [TestMethod]
        public async Task SendInvitationAsync_ClientIdMissing_ReturnsEmpty()
        {
            var config = BuildConfig(clientId: null);
            var service = CreateService(config);
            var result = await service.SendInvitationAsync("test@example.com", "Test User", null);
            Assert.AreEqual(string.Empty, result);
        }

        [TestMethod]
        public async Task SendInvitationAsync_ClientSecretMissing_ReturnsEmpty()
        {
            var config = BuildConfig(clientSecret: null);
            var service = CreateService(config);
            var result = await service.SendInvitationAsync("test@example.com", "Test User", null);
            Assert.AreEqual(string.Empty, result);
        }

        [TestMethod]
        [DataRow("{\"inviteRedeemUrl\":\"https://redeem\"}", new[] { "inviteRedeemUrl" }, "https://redeem", DisplayName = "top level")]
        [DataRow("{\"invitedUser\":{\"id\":\"abc\"}}", new[] { "invitedUser", "id" }, "abc", DisplayName = "nested")]
        [DataRow("{\"error\":{\"code\":\"BadRequest\",\"message\":\"x@y.z\"}}", new[] { "error", "code" }, "BadRequest", DisplayName = "error code")]
        [DataRow("{\"invitedUser\":{}}", new[] { "invitedUser", "id" }, null, DisplayName = "missing")]
        [DataRow("{\"invitedUser\":\"abc\"}", new[] { "invitedUser", "id" }, null, DisplayName = "not an object")]
        [DataRow("{\"count\":3}", new[] { "count" }, null, DisplayName = "not a string")]
        [DataRow("not json", new[] { "error", "code" }, null, DisplayName = "unparseable")]
        public void ReadString_ReadsOnlyTheRequestedValue(string json, string[] path, string? expected)
        {
            Assert.AreEqual(expected, GraphService.ReadString(json, path));
        }

        [TestMethod]
        [DataRow(null, DisplayName = "Graph sends its own email")]
        [DataRow("smtp.test.example", DisplayName = "branded email sent instead")]
        public async Task SendInvitationAsync_ReturnsTheRedeemUrl_WithoutLoggingIt(string? smtpHost)
        {
            var graph = new StubGraphHandler(
                HttpStatusCode.Created,
                "{\"inviteRedeemUrl\":\"https://redeem.test.example/secret\",\"invitedUserEmailAddress\":\"invitee@test.example\",\"invitedUser\":{\"id\":\"user-123\"}}");
            var logger = new RecordingLogger();
            var service = new TokenStubbedGraphService(BuildConfig(smtpHost: smtpHost), graph, logger);

            var result = await service.SendInvitationAsync("invitee@test.example", "Invitee", null);

            Assert.AreEqual("https://redeem.test.example/secret", result);
            Assert.AreEqual("Bearer stub-token", graph.Authorization);
            StringAssert.Contains(graph.Body, "\"sendInvitationMessage\":" + (smtpHost == null ? "true" : "false"));
            var logged = string.Join("\n", logger.Messages);
            StringAssert.Contains(logged, "user-123");
            Assert.IsFalse(logged.Contains("redeem.test.example", StringComparison.Ordinal), logged);
            Assert.IsFalse(logged.Contains("invitee@test.example", StringComparison.Ordinal), logged);
        }

        [TestMethod]
        [DataRow(null, "https://app.test.example", DisplayName = "configured site when none is given")]
        [DataRow("https://preview.test.example/", "https://preview.test.example/", DisplayName = "the site the request came from")]
        public async Task SendInvitationAsync_SendsTheInviteeToTheGivenSite(string? redirectUrl, string expected)
        {
            var graph = new StubGraphHandler(HttpStatusCode.Created, "{\"inviteRedeemUrl\":\"https://redeem\"}");
            var service = new TokenStubbedGraphService(BuildConfig(), graph, new RecordingLogger());

            await service.SendInvitationAsync("invitee@test.example", "Invitee", redirectUrl);

            using var body = System.Text.Json.JsonDocument.Parse(graph.Body);
            Assert.AreEqual(expected, body.RootElement.GetProperty("inviteRedirectUrl").GetString());
        }

        [TestMethod]
        public async Task SendInvitationAsync_OnFailure_LogsGraphsReasonWithoutTheAddress()
        {
            var graph = new StubGraphHandler(
                HttpStatusCode.BadRequest,
                "{\"error\":{\"code\":\"BadRequest\",\"message\":\"The invited address invitee@test.example is invalid.\"}}");
            var logger = new RecordingLogger();
            var service = new TokenStubbedGraphService(BuildConfig(), graph, logger);

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => service.SendInvitationAsync("invitee@test.example", "Invitee", null));

            var logged = string.Join("\n", logger.Messages);
            StringAssert.Contains(logged, "BadRequest");
            StringAssert.Contains(logged, "The invited address <address> is invalid.");
            Assert.IsFalse(logged.Contains("invitee@test.example", StringComparison.Ordinal), logged);
        }

        [TestMethod]
        [DataRow("https://app.test.example/", "https://app.test.example/", DisplayName = "a public https site")]
        [DataRow("http://localhost:8080/", "https://myapps.microsoft.com/?tenantid=t-1", DisplayName = "local")]
        [DataRow("https://localhost:8080/", "https://myapps.microsoft.com/?tenantid=t-1", DisplayName = "local over https")]
        [DataRow("https://127.0.0.1/", "https://myapps.microsoft.com/?tenantid=t-1", DisplayName = "loopback address")]
        [DataRow("http://app.test.example/", "https://myapps.microsoft.com/?tenantid=t-1", DisplayName = "plain http")]
        [DataRow(null, "https://myapps.microsoft.com/?tenantid=t-1", DisplayName = "none")]
        [DataRow("not a url", "https://myapps.microsoft.com/?tenantid=t-1", DisplayName = "not a url")]
        public void GraphRedirect_GivesGraphOnlyAnAddressItAccepts(string? url, string expected)
        {
            Assert.AreEqual(expected, GraphService.GraphRedirect(url, "t-1"));
        }

        [TestMethod]
        [DataRow(null, null, DisplayName = "no message")]
        [DataRow("Invalid redirect URL.", "Invalid redirect URL.", DisplayName = "no address")]
        [DataRow("a.b+c@d.example and 'x@y.z'", "<address> and '<address>'", DisplayName = "addresses")]
        public void MaskAddresses_ReplacesEveryAddress(string? text, string? expected)
        {
            Assert.AreEqual(expected, GraphService.MaskAddresses(text));
        }

        [TestMethod]
        public async Task SendInvitationAsync_WithoutARedeemUrlInTheResponse_ReturnsEmpty()
        {
            var service = new TokenStubbedGraphService(
                BuildConfig(), new StubGraphHandler(HttpStatusCode.Created, "{}"), new RecordingLogger());

            Assert.AreEqual(string.Empty, await service.SendInvitationAsync("invitee@test.example", "Invitee", null));
        }

        [TestMethod]
        public async Task RemoveGuestAsync_ForAGuest_LooksItUpThenDeletesIt()
        {
            var id = Guid.NewGuid();
            var graph = new StubGraphHandler(
                (HttpStatusCode.OK, "{\"userType\":\"Guest\"}"),
                (HttpStatusCode.NoContent, string.Empty));
            var service = new TokenStubbedGraphService(BuildConfig(), graph, new RecordingLogger());

            Assert.AreEqual(GuestRemoval.Removed, await service.RemoveGuestAsync(id.ToString()));

            CollectionAssert.AreEqual(
                new[]
                {
                    $"GET https://graph.microsoft.com/v1.0/users/{id}?$select=userType",
                    $"DELETE https://graph.microsoft.com/v1.0/users/{id}",
                },
                graph.Requests);
            Assert.AreEqual("Bearer stub-token", graph.Authorization);
        }

        [TestMethod]
        public async Task RemoveGuestAsync_ForAMember_NeverDeletesIt()
        {
            var graph = new StubGraphHandler((HttpStatusCode.OK, "{\"userType\":\"Member\"}"));
            var service = new TokenStubbedGraphService(BuildConfig(), graph, new RecordingLogger());

            Assert.AreEqual(GuestRemoval.NotGuest, await service.RemoveGuestAsync(Guid.NewGuid().ToString()));
            Assert.IsFalse(graph.Requests.Any(r => r.StartsWith("DELETE", StringComparison.Ordinal)));
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound, HttpStatusCode.NoContent, GuestRemoval.NotFound, DisplayName = "no such account")]
        [DataRow(HttpStatusCode.OK, HttpStatusCode.NotFound, GuestRemoval.NotFound, DisplayName = "gone before the delete")]
        [DataRow(HttpStatusCode.Forbidden, HttpStatusCode.NoContent, GuestRemoval.Failed, DisplayName = "look-up refused")]
        [DataRow(HttpStatusCode.OK, HttpStatusCode.Forbidden, GuestRemoval.Failed, DisplayName = "delete refused")]
        public async Task RemoveGuestAsync_ReportsWhatGraphSaid(HttpStatusCode lookup, HttpStatusCode delete, GuestRemoval expected)
        {
            var graph = new StubGraphHandler(
                (lookup, lookup == HttpStatusCode.OK ? "{\"userType\":\"Guest\"}" : "{\"error\":{\"code\":\"Authorization_RequestDenied\",\"message\":\"Denied for a@b.example\"}}"),
                (delete, delete == HttpStatusCode.Forbidden ? "{\"error\":{\"code\":\"Authorization_RequestDenied\"}}" : string.Empty));
            var logger = new RecordingLogger();
            var service = new TokenStubbedGraphService(BuildConfig(), graph, logger);

            Assert.AreEqual(expected, await service.RemoveGuestAsync(Guid.NewGuid().ToString()));

            var logged = string.Join("\n", logger.Messages);
            Assert.IsFalse(logged.Contains("a@b.example", StringComparison.Ordinal), logged);
            if (expected == GuestRemoval.Failed)
            {
                StringAssert.Contains(logged, "Authorization_RequestDenied");
            }
        }

        [TestMethod]
        public async Task RemoveGuestAsync_WhenGraphCannotBeReached_ReportsFailed()
        {
            var service = new TokenStubbedGraphService(BuildConfig(), new StubGraphHandler(), new RecordingLogger());

            Assert.AreEqual(GuestRemoval.Failed, await service.RemoveGuestAsync(Guid.NewGuid().ToString()));
        }

        [TestMethod]
        public async Task RemoveGuestAsync_WithoutGraphCredentials_ReportsNotConfigured()
        {
            Assert.AreEqual(GuestRemoval.NotConfigured, await CreateService(BuildConfig(clientSecret: null)).RemoveGuestAsync(Guid.NewGuid().ToString()));
        }

        [TestMethod]
        public async Task RemoveGuestAsync_ForAnIdThatIsNotAGuid_CallsNothing()
        {
            var graph = new StubGraphHandler((HttpStatusCode.OK, "{\"userType\":\"Guest\"}"));
            var service = new TokenStubbedGraphService(BuildConfig(), graph, new RecordingLogger());

            Assert.AreEqual(GuestRemoval.NotFound, await service.RemoveGuestAsync("../me"));
            Assert.AreEqual(0, graph.Requests.Count);
        }

        private static IConfiguration BuildConfig(
            string? tenantId = "test-tenant-id",
            string? clientId = "test-client-id",
            string? clientSecret = "test-client-secret",
            string? redirectUrl = "https://app.test.example",
            string? smtpHost = null)
        {
            var dict = new Dictionary<string, string?>();
            if (tenantId != null)
            {
                dict["Graph:TenantId"] = tenantId;
            }

            if (clientId != null)
            {
                dict["Graph:ClientId"] = clientId;
            }

            if (clientSecret != null)
            {
                dict["Graph:ClientSecret"] = clientSecret;
            }

            if (redirectUrl != null)
            {
                dict["Graph:InviteRedirectUrl"] = redirectUrl;
            }

            if (smtpHost != null)
            {
                dict["Smtp:Host"] = smtpHost;
            }

            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        private static GraphService CreateService(IConfiguration config)
        {
            var httpFactory = new Mock<IHttpClientFactory>().Object;
            var logger = new Mock<ILogger<GraphService>>().Object;
            return new GraphService(config, httpFactory, logger);
        }

        /// <summary>Skips Entra: the token is fixed and Graph is answered by a stub handler.</summary>
        private sealed class TokenStubbedGraphService : GraphService
        {
            public TokenStubbedGraphService(IConfiguration configuration, StubGraphHandler graph, ILogger<GraphService> logger)
                : base(configuration, FactoryFor(graph), logger)
            {
            }

            protected override Task<string> AcquireTokenAsync(string tenantId, string clientId, string clientSecret) =>
                Task.FromResult("stub-token");

            private static IHttpClientFactory FactoryFor(StubGraphHandler graph)
            {
                var factory = new Mock<IHttpClientFactory>();
                factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(graph, disposeHandler: false));
                return factory.Object;
            }
        }

        /// <summary>
        /// Answers requests with canned Graph responses in turn (the last repeats) and records what
        /// was sent. With no responses it fails as an unreachable Graph would.
        /// </summary>
        private sealed class StubGraphHandler : HttpMessageHandler
        {
            private readonly Queue<(HttpStatusCode Status, string Body)> _responses;
            private (HttpStatusCode Status, string Body) _last;

            public StubGraphHandler(HttpStatusCode status, string response)
                : this((status, response))
            {
            }

            public StubGraphHandler(params (HttpStatusCode Status, string Body)[] responses)
            {
                _responses = new Queue<(HttpStatusCode, string)>(responses);
            }

            public string? Authorization { get; private set; }

            public string Body { get; private set; } = string.Empty;

            public List<string> Requests { get; } = new List<string>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add($"{request.Method} {request.RequestUri}");
                Authorization = request.Headers.Authorization?.ToString();
                Body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
                if (_responses.Count > 0)
                {
                    _last = _responses.Dequeue();
                }
                else if (_last == default)
                {
                    throw new HttpRequestException("Graph unreachable.");
                }

                return new HttpResponseMessage(_last.Status) { Content = new StringContent(_last.Body) };
            }
        }

        /// <summary>Keeps every formatted log message, so a test can check what would leave the app.</summary>
        private sealed class RecordingLogger : ILogger<GraphService>
        {
            public List<string> Messages { get; } = new List<string>();

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Messages.Add(formatter(state, exception));
        }
    }
}
