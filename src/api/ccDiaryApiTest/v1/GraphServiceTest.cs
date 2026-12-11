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

        /// <summary>Answers every request with one canned Graph response and records what was sent.</summary>
        private sealed class StubGraphHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode _status;
            private readonly string _response;

            public StubGraphHandler(HttpStatusCode status, string response)
            {
                _status = status;
                _response = response;
            }

            public string? Authorization { get; private set; }

            public string Body { get; private set; } = string.Empty;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Authorization = request.Headers.Authorization?.ToString();
                Body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(_status) { Content = new StringContent(_response) };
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
