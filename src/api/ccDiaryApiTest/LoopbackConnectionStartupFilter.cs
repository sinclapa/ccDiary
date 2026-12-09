// <copyright file="LoopbackConnectionStartupFilter.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest
{
    using System.Net;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Hosting;

    /// <summary>
    /// Makes test requests arrive the way the Functions host's do: over loopback.
    /// </summary>
    /// <remarks>
    /// The in-memory test server leaves the remote address unset. In Azure the app's only caller is
    /// the Functions host on loopback, and the rate limiters trust the platform's <c>Client-IP</c>
    /// only on such a connection. Giving tests the same footing lets a test name its caller with
    /// that header, through the real middleware.
    /// </remarks>
    internal sealed class LoopbackConnectionStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress ??= IPAddress.Loopback;
                return nextMiddleware(context);
            });

            next(app);
        };
    }
}
