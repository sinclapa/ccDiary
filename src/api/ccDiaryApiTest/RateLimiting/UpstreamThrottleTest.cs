// <copyright file="UpstreamThrottleTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.RateLimiting
{
    using System.Diagnostics;
    using ccDiaryApi.RateLimiting;
    using Microsoft.Extensions.Options;

    [TestClass]
    public class UpstreamThrottleTest
    {
        [TestMethod]
        public async Task TryEnterAsync_RefusesOnceTheTurnIsTakenAndNoOneMayWait()
        {
            using var throttle = Create(TimeSpan.FromHours(1), queueLimit: 0);

            Assert.IsTrue(await throttle.TryEnterAsync(Upstream.Nominatim));
            Assert.IsFalse(await throttle.TryEnterAsync(Upstream.Nominatim));
        }

        [TestMethod]
        public async Task TryEnterAsync_CountsEachUpstreamSeparately()
        {
            using var throttle = Create(TimeSpan.FromHours(1), queueLimit: 0);

            Assert.IsTrue(await throttle.TryEnterAsync(Upstream.Nominatim));
            Assert.IsTrue(await throttle.TryEnterAsync(Upstream.Osrm));
        }

        [TestMethod]
        public async Task TryEnterAsync_LetsAQueuedCallGoAfterTheInterval()
        {
            var interval = TimeSpan.FromMilliseconds(200);
            using var throttle = Create(interval, queueLimit: 1);
            Assert.IsTrue(await throttle.TryEnterAsync(Upstream.Osrm));

            var waited = Stopwatch.StartNew();
            Assert.IsTrue(await throttle.TryEnterAsync(Upstream.Osrm));

            Assert.IsTrue(waited.Elapsed >= interval / 2, $"waited only {waited.Elapsed}");
        }

        private static UpstreamThrottle Create(TimeSpan interval, int queueLimit) =>
            new UpstreamThrottle(Options.Create(new RateLimitingOptions
            {
                UpstreamInterval = interval,
                UpstreamQueueLimit = queueLimit,
            }));
    }
}
