// <copyright file="InviteRedirect.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using System.Text.RegularExpressions;

    /// <summary>
    /// Decides where an invitation sends someone once they have accepted it: the site they asked
    /// from, when that is one of this environment's own sites.
    /// </summary>
    /// <remarks>
    /// The site is taken from the <c>Origin</c> header of the request for access, which anyone can
    /// set when calling the API directly. Microsoft sends the invitee wherever the invitation says,
    /// so an origin that is not on the list is never kept: otherwise a request could steer the
    /// person an admin approves to a site of the requester's choosing.
    /// </remarks>
    public static partial class InviteRedirect
    {
        /// <summary>The configured landing page, used when the request's own site is not known.</summary>
        public const string UrlSetting = "Graph:InviteRedirectUrl";

        /// <summary>Further origins invitations may land on, such as a custom domain; comma or semicolon separated.</summary>
        public const string OriginsSetting = "Graph:InviteRedirectOrigins";

        private const string StaticWebAppsSuffix = ".azurestaticapps.net";

        /// <summary>
        /// Returns <paramref name="origin"/> in canonical form when invitations may land there, else null.
        /// </summary>
        /// <param name="origin">The <c>Origin</c> header of the request for access.</param>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The origin, as <c>scheme://host[:port]</c>, or null.</returns>
        public static string? AllowedOrigin(string? origin, IConfiguration configuration)
        {
            if (!TryParseOrigin(origin, out var requested))
            {
                return null;
            }

            var allowed = AllowedOrigins(configuration).ToList();
            if (allowed.Any(a => SameOrigin(a, requested)))
            {
                return Format(requested);
            }

            // A pull-request preview of a Static Web App is served from the site's own hostname
            // with "-<environment>" added to its first label and the region inserted before the
            // rest: purple-wave-0565cac03-179.westeurope.6.azurestaticapps.net for
            // purple-wave-0565cac03.6.azurestaticapps.net.
            return allowed.Any(a => IsPreviewOf(requested, a)) ? Format(requested) : null;
        }

        /// <summary>Where the invitation should send the invitee.</summary>
        /// <param name="requestedFrom">The origin recorded with the request, if any.</param>
        /// <param name="configuration">The application configuration.</param>
        /// <returns>The site's root, or the configured landing page when the request's site is unknown.</returns>
        public static string? Target(string? requestedFrom, IConfiguration configuration)
        {
            var origin = AllowedOrigin(requestedFrom, configuration);
            return origin != null ? origin + "/" : configuration[UrlSetting];
        }

        private static IEnumerable<Uri> AllowedOrigins(IConfiguration configuration)
        {
            var configured = new List<string?> { configuration[UrlSetting] };
            configured.AddRange((configuration[OriginsSetting] ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            foreach (var value in configured)
            {
                if (TryParseOrigin(value, out var uri))
                {
                    yield return uri;
                }
            }
        }

        private static bool TryParseOrigin(string? value, out Uri uri)
        {
            uri = null!;
            if (string.IsNullOrWhiteSpace(value)
                || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed)
                || (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp)
                || !string.IsNullOrEmpty(parsed.UserInfo))
            {
                return false;
            }

            uri = parsed;
            return true;
        }

        private static bool SameOrigin(Uri a, Uri b) =>
            a.Scheme == b.Scheme
            && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
            && a.Port == b.Port;

        private static bool IsPreviewOf(Uri requested, Uri site)
        {
            if (requested.Scheme != Uri.UriSchemeHttps
                || site.Scheme != Uri.UriSchemeHttps
                || !requested.IsDefaultPort
                || !site.Host.EndsWith(StaticWebAppsSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var dot = site.Host.IndexOf('.');
            var name = site.Host[..dot];
            var rest = site.Host[dot..];
            var host = requested.Host;

            return host.EndsWith(rest, StringComparison.OrdinalIgnoreCase)
                && host.Length > rest.Length + name.Length + 1
                && host.StartsWith(name + "-", StringComparison.OrdinalIgnoreCase)
                && PreviewLabel().IsMatch(host[(name.Length + 1) ..^rest.Length]);
        }

        private static string Format(Uri uri) =>
            uri.IsDefaultPort
                ? $"{uri.Scheme}://{uri.Host.ToLowerInvariant()}"
                : $"{uri.Scheme}://{uri.Host.ToLowerInvariant()}:{uri.Port}";

        // The environment's name, then optionally the region: "179" or "179.westeurope".
        [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9]+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
        private static partial Regex PreviewLabel();
    }
}
