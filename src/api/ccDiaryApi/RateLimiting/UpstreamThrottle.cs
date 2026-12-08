// <copyright file="UpstreamThrottle.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    using System.Threading.RateLimiting;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// One limiter per upstream service, shared by every caller of this instance.
    /// </summary>
    /// <remarks>
    /// The per-caller limits cannot keep the app within a service's own rate: many callers, each
    /// within its allowance, can still add up to more than a request a second, and it is the app's
    /// address and user agent that a service blocks. Callers queue for a turn. Once the queue is
    /// full, further calls are refused rather than left to wait.
    /// </remarks>
    public sealed class UpstreamThrottle : IUpstreamThrottle, IDisposable
    {
        private readonly Dictionary<Upstream, RateLimiter> _limiters;

        /// <summary>Initializes a new instance of the <see cref="UpstreamThrottle"/> class.</summary>
        /// <param name="options">The rate limiting options.</param>
        public UpstreamThrottle(IOptions<RateLimitingOptions> options)
        {
            var limits = options.Value;
            _limiters = Enum.GetValues<Upstream>().ToDictionary(
                upstream => upstream,
                _ => (RateLimiter)new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = 1,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = limits.UpstreamInterval,
                    QueueLimit = limits.UpstreamQueueLimit,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true,
                }));
        }

        /// <inheritdoc/>
        public async ValueTask<bool> TryEnterAsync(Upstream upstream, CancellationToken cancellationToken = default)
        {
            using var lease = await _limiters[upstream].AcquireAsync(1, cancellationToken);
            return lease.IsAcquired;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            foreach (var limiter in _limiters.Values)
            {
                limiter.Dispose();
            }
        }
    }
}
