// <copyright file="Upstream.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    /// <summary>The free services the map proxy relays to that set a request rate.</summary>
    public enum Upstream
    {
        /// <summary>OpenStreetMap's geocoder.</summary>
        Nominatim,

        /// <summary>The public OSRM routing demo server.</summary>
        Osrm,
    }
}
