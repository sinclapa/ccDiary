// <copyright file="ClientAddressKind.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    /// <summary>What kind of address a caller presented.</summary>
    public enum ClientAddressKind
    {
        /// <summary>No address: the in-memory test server, for one.</summary>
        Unknown,

        /// <summary>This machine.</summary>
        Loopback,

        /// <summary>A private, shared or link-local range: a proxy's view, not a caller's.</summary>
        Private,

        /// <summary>A routable address: a real caller.</summary>
        Public,
    }
}
