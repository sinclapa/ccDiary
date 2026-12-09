// <copyright file="ClientAddressReporter.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    using System.Collections.Concurrent;

    /// <summary>
    /// Records, once per kind of address, what the rate limiters are keying callers by.
    /// </summary>
    /// <remarks>
    /// A per-caller limit only works if the caller's own address reaches the app. Whether it does
    /// depends on the hosting platform, which no test here can stand in for. If every request
    /// arrives from a private or loopback address, every caller shares one allowance. This makes
    /// that visible in the logs without logging an address: it reports the kinds and the names of
    /// the forwarding headers present, never their values.
    /// </remarks>
    public class ClientAddressReporter
    {
        /// <summary>The headers that may carry a caller's address on this platform.</summary>
        private static readonly string[] ForwardingHeaders =
        {
            "X-Forwarded-For",
            "X-Client-IP",
            "Client-IP",
            "X-Azure-ClientIP",
        };

        private readonly ConcurrentDictionary<ClientAddressKind, bool> _seen = new ConcurrentDictionary<ClientAddressKind, bool>();
        private readonly ILogger<ClientAddressReporter> _logger;

        /// <summary>Initializes a new instance of the <see cref="ClientAddressReporter"/> class.</summary>
        /// <param name="logger">The logger.</param>
        public ClientAddressReporter(ILogger<ClientAddressReporter> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Reports the kind of address the request is counted against, the first time this instance
        /// sees that kind.
        /// </summary>
        /// <param name="context">The request.</param>
        public void Observe(HttpContext context)
        {
            var kind = ClientAddress.Classify(ClientAddress.Resolve(context));
            if (!_seen.TryAdd(kind, true))
            {
                return;
            }

            _logger.LogInformation(
                "Rate limiting keys callers by {AddressKind} addresses. Forwarding headers: {ForwardingHeaders}",
                kind,
                DescribeForwardingHeaders(context.Request.Headers));
        }

        /// <summary>Names the forwarding headers present, each with the kind of its first address.</summary>
        /// <param name="headers">The request headers.</param>
        /// <returns>For example <c>X-Client-IP=Public</c>, or <c>none</c>.</returns>
        internal static string DescribeForwardingHeaders(IHeaderDictionary headers)
        {
            var present = ForwardingHeaders
                .Where(name => headers.ContainsKey(name))
                .Select(name =>
                {
                    var first = headers[name].ToString().Split(',')[0];
                    return $"{name}={ClientAddress.Classify(ClientAddress.Parse(first))}";
                })
                .ToList();

            return present.Count == 0 ? "none" : string.Join(", ", present);
        }
    }
}
