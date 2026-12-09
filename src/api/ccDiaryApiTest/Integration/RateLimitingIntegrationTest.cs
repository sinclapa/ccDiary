// <copyright file="RateLimitingIntegrationTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.Integration
{
    using System.Net;
    using System.Net.Http.Json;
    using ccDiaryApi.RateLimiting;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Mvc.Testing;

    /// <summary>
    /// The per-caller limits on the endpoints anyone can call, through the real pipeline.
    /// </summary>
    /// <remarks>
    /// Each request arrives as it does on Azure: over loopback, with a loopback
    /// <c>X-Forwarded-For</c> and the caller in the platform's <c>Client-IP</c>. Each test uses
    /// addresses no other test uses, so the tests cannot spend each other's allowance. The requests
    /// are ones the app answers without writing anything or calling out: the limiter counts them
    /// all the same.
    /// </remarks>
    [TestClass]
    public class RateLimitingIntegrationTest
    {
        private const string UnknownTileUrl = "/api/v1/MapTile/Tile/nosuch/1/0/0";

        private static WebApplicationFactory<Program> _factory = null!;

        [ClassInitialize]
        public static void ClassInit(TestContext context) =>
            _factory = SharedTestFactory.Factory.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("RateLimiting:AccessRequestPermitLimit", "2");
                builder.UseSetting("RateLimiting:MapProxyBurst", "3");
                builder.UseSetting("RateLimiting:MapProxyReplenishmentPeriod", "01:00:00");
            });

        [ClassCleanup]
        public static void ClassCleanup() => _factory.Dispose();

        [TestMethod]
        public async Task Submit_PastTheLimit_IsRefusedWith429_InAFormTheRegisterPageCanRead()
        {
            using var client = _factory.CreateClient();
            const string caller = "203.0.113.10";

            Assert.AreEqual(HttpStatusCode.BadRequest, (await SubmitAsync(client, caller)).StatusCode);
            Assert.AreEqual(HttpStatusCode.BadRequest, (await SubmitAsync(client, caller)).StatusCode);
            using var refused = await SubmitAsync(client, caller);

            Assert.AreEqual(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.IsNotNull(refused.Headers.RetryAfter?.Delta, "no Retry-After");
            Assert.AreEqual("*", string.Join(",", refused.Headers.GetValues("Access-Control-Allow-Origin")));
            var body = await refused.Content.ReadFromJsonAsync<Dictionary<string, object>>();
            StringAssert.Contains(body!["message"].ToString(), "Too many requests");
        }

        [TestMethod]
        public async Task Submit_CountsEachCallerSeparately()
        {
            using var client = _factory.CreateClient();
            for (var i = 0; i < 3; i++)
            {
                await SubmitAsync(client, "203.0.113.20");
            }

            Assert.AreEqual(HttpStatusCode.BadRequest, (await SubmitAsync(client, "203.0.113.21")).StatusCode);
        }

        [TestMethod]
        public async Task MapProxy_PastTheBurst_RefusesEveryMapEndpoint_ButNothingElse()
        {
            using var client = _factory.CreateClient();
            const string caller = "203.0.113.30";

            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(HttpStatusCode.NotFound, (await GetAsync(client, UnknownTileUrl, caller)).StatusCode);
            }

            Assert.AreEqual(HttpStatusCode.TooManyRequests, (await GetAsync(client, UnknownTileUrl, caller)).StatusCode);
            Assert.AreEqual(HttpStatusCode.TooManyRequests, (await GetAsync(client, "/api/v1/MapTile/Geocode?q=", caller)).StatusCode);
            Assert.AreEqual(HttpStatusCode.OK, (await GetAsync(client, "/api/v1/AppInfo/Get", caller)).StatusCode);
            Assert.AreEqual(HttpStatusCode.NotFound, (await GetAsync(client, UnknownTileUrl, "203.0.113.31")).StatusCode);
        }

        [TestMethod]
        public async Task MapProxy_KeysAnIPv6CallerByItsSlash64()
        {
            using var client = _factory.CreateClient();
            for (var i = 0; i < 3; i++)
            {
                await GetAsync(client, UnknownTileUrl, $"2001:db8:5:6::{i + 1}");
            }

            Assert.AreEqual(HttpStatusCode.TooManyRequests, (await GetAsync(client, UnknownTileUrl, "2001:db8:5:6::99")).StatusCode);
            Assert.AreEqual(HttpStatusCode.NotFound, (await GetAsync(client, UnknownTileUrl, "2001:db8:5:7::1")).StatusCode);
        }

        private static Task<HttpResponseMessage> SubmitAsync(HttpClient client, string caller)
        {
            // Invalid, so nothing is stored: validation runs after the limiter has counted it.
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/AccessRequest/Submit")
            {
                Content = JsonContent.Create(new { displayName = string.Empty, email = "not-an-address" }),
            };
            FromCaller(request, caller);
            request.Headers.Add("Origin", "https://site.test.example");
            return client.SendAsync(request);
        }

        private static Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string caller)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            FromCaller(request, caller);
            return client.SendAsync(request);
        }

        /// <summary>Addresses a request the way the platform does on Azure.</summary>
        private static void FromCaller(HttpRequestMessage request, string caller)
        {
            // What dev showed: after UseForwardedHeaders the address is still loopback, and only
            // Client-IP names the caller. A loopback X-Forwarded-For stands in for the host's header.
            request.Headers.Add("X-Forwarded-For", "127.0.0.1");
            request.Headers.Add(ClientAddress.PlatformClientHeader, caller.Contains(':') ? $"[{caller}]:50000" : $"{caller}:50000");
        }
    }
}
