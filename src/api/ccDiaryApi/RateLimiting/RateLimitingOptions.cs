// <copyright file="RateLimitingOptions.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    /// <summary>
    /// Limits on the endpoints anyone can call, and on the free services the map proxy relays to.
    /// </summary>
    /// <remarks>
    /// Bound from the <c>RateLimiting</c> section. No deployed environment sets it, so these defaults
    /// are the limits; the tests override them. The limiters are held in memory, so each instance of
    /// the function app counts on its own.
    /// </remarks>
    public class RateLimitingOptions
    {
        /// <summary>The configuration section the options bind from.</summary>
        public const string SectionName = "RateLimiting";

        /// <summary>Gets or sets how many access requests one caller may submit in a window.</summary>
        /// <remarks>
        /// A person submits once. The end-to-end run submits a handful, and its one retry can double
        /// that, which still fits.
        /// </remarks>
        public int AccessRequestPermitLimit { get; set; } = 10;

        /// <summary>Gets or sets the window <see cref="AccessRequestPermitLimit"/> applies to.</summary>
        public TimeSpan AccessRequestWindow { get; set; } = TimeSpan.FromHours(1);

        /// <summary>Gets or sets how many map proxy requests one caller may make in a burst.</summary>
        /// <remarks>
        /// A diary day shows a map inline for each entry, each a few dozen tiles, doubled where the
        /// sea chart overlay is drawn. Browsers keep tiles for a day, so revisits cost nothing.
        /// </remarks>
        public int MapProxyBurst { get; set; } = 600;

        /// <summary>Gets or sets how many map proxy requests one caller regains each period.</summary>
        public int MapProxyTokensPerPeriod { get; set; } = 10;

        /// <summary>Gets or sets the period <see cref="MapProxyTokensPerPeriod"/> is regained over.</summary>
        public TimeSpan MapProxyReplenishmentPeriod { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>Gets or sets the least time between two calls to one upstream service.</summary>
        /// <remarks>
        /// Nominatim's usage policy allows an application one request a second, and the public OSRM
        /// demo server is held to the same. Only cache misses reach either.
        /// </remarks>
        public TimeSpan UpstreamInterval { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>Gets or sets how many calls may wait for an upstream service before more are refused.</summary>
        public int UpstreamQueueLimit { get; set; } = 5;
    }
}
