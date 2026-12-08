// <copyright file="RateLimitPolicies.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    /// <summary>The names of the rate limiting policies the controllers apply.</summary>
    public static class RateLimitPolicies
    {
        /// <summary>Anonymous access requests: a few an hour per caller.</summary>
        public const string AccessRequest = "access-request";

        /// <summary>The map proxy: a generous burst per caller, then a steady rate.</summary>
        public const string MapProxy = "map-proxy";
    }
}
