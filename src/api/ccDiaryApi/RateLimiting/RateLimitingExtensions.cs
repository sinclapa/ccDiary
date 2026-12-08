// <copyright file="RateLimitingExtensions.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    using System.Globalization;
    using System.Threading.RateLimiting;
    using Microsoft.AspNetCore.RateLimiting;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Registers the per-caller limits on the endpoints anyone can call.
    /// </summary>
    /// <remarks>
    /// Only endpoints carrying <c>[EnableRateLimiting]</c> are limited. A refusal answers 429 with
    /// <c>Retry-After</c>, and is counted by the ASP.NET Core rate limiting metrics rather than logged,
    /// so a flood of refusals does not become a flood of log lines.
    /// </remarks>
    public static class RateLimitingExtensions
    {
        private const string RejectionBody =
            "{\"title\":\"Too many requests.\",\"status\":429,\"message\":\"Too many requests. Please wait a while and try again.\"}";

        /// <summary>Adds the rate limiting policies and the upstream throttle.</summary>
        /// <param name="services">The service collection.</param>
        /// <param name="configuration">The configuration holding the <c>RateLimiting</c> section.</param>
        /// <returns>The same collection, for chaining.</returns>
        public static IServiceCollection AddCcDiaryRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<RateLimitingOptions>(configuration.GetSection(RateLimitingOptions.SectionName));
            services.AddSingleton<ClientAddressReporter>();
            services.AddSingleton<IUpstreamThrottle, UpstreamThrottle>();

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = OnRejectedAsync;

                options.AddPolicy(RateLimitPolicies.AccessRequest, context =>
                {
                    var limits = Limits(context);
                    return RateLimitPartition.GetFixedWindowLimiter(PartitionKey(context), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.AccessRequestPermitLimit,
                        Window = limits.AccessRequestWindow,
                        QueueLimit = 0,
                    });
                });

                options.AddPolicy(RateLimitPolicies.MapProxy, context =>
                {
                    var limits = Limits(context);
                    return RateLimitPartition.GetTokenBucketLimiter(PartitionKey(context), _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = limits.MapProxyBurst,
                        TokensPerPeriod = limits.MapProxyTokensPerPeriod,
                        ReplenishmentPeriod = limits.MapProxyReplenishmentPeriod,
                        QueueLimit = 0,
                    });
                });
            });

            return services;
        }

        private static RateLimitingOptions Limits(HttpContext context) =>
            context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;

        private static string PartitionKey(HttpContext context)
        {
            context.RequestServices.GetRequiredService<ClientAddressReporter>().Observe(context);
            return ClientAddress.PartitionKey(context.Connection.RemoteIpAddress);
        }

        private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
        {
            var response = context.HttpContext.Response;
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            }

            // The register page shows the body's message, as it does for a conflict.
            response.ContentType = "application/problem+json";
            await response.WriteAsync(RejectionBody, cancellationToken);
        }
    }
}
