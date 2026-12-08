// <copyright file="IUpstreamThrottle.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    /// <summary>Keeps the app's own calls to an upstream service within that service's rate.</summary>
    public interface IUpstreamThrottle
    {
        /// <summary>Waits for a turn to call an upstream service.</summary>
        /// <param name="upstream">The service.</param>
        /// <param name="cancellationToken">A cancellation token.</param>
        /// <returns>True when the call may go ahead; false when too many are already waiting.</returns>
        ValueTask<bool> TryEnterAsync(Upstream upstream, CancellationToken cancellationToken = default);
    }
}
