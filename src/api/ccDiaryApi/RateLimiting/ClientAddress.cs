// <copyright file="ClientAddress.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.RateLimiting
{
    using System.Net;
    using System.Net.Sockets;

    /// <summary>
    /// Turns a caller's address into the key the rate limiters count against.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Behind the Functions host the connection's address says nothing about the caller: the host
    /// connects over loopback, and on dev the address was still loopback after
    /// <c>UseForwardedHeaders</c>, so the host's <c>X-Forwarded-For</c> adds nothing. Keying by it
    /// put every caller in one allowance.
    /// The caller's address arrives in <c>Client-IP</c>, which the platform's front end sets: a
    /// private address sent in that header to dev arrived as the sender's own public one, so a
    /// caller cannot choose its own key. See <see cref="Resolve"/>.
    /// </para>
    /// <para>
    /// An IPv6 caller is keyed by its /64, the block one subscriber is normally given, so rotating
    /// the low bits of an address does not buy a fresh allowance.
    /// </para>
    /// </remarks>
    public static class ClientAddress
    {
        /// <summary>The key shared by callers whose address is unknown.</summary>
        public const string UnknownKey = "unknown";

        /// <summary>The header the platform's front end sets to the caller's address.</summary>
        public const string PlatformClientHeader = "Client-IP";

        /// <summary>Finds the address a request is counted against.</summary>
        /// <param name="context">The request.</param>
        /// <returns>
        /// The first address in <see cref="PlatformClientHeader"/> when the request came over loopback,
        /// as only the Functions host's can; otherwise, or when the header holds no address, the
        /// connection's own address after <c>UseForwardedHeaders</c>.
        /// </returns>
        /// <remarks>
        /// A direct caller's header is ignored, so outside Azure it cannot pick its own key either.
        /// </remarks>
        public static IPAddress? Resolve(HttpContext context)
        {
            var remote = context.Connection.RemoteIpAddress;
            if (Classify(remote) != ClientAddressKind.Loopback)
            {
                return remote;
            }

            var first = context.Request.Headers[PlatformClientHeader].ToString().Split(',')[0];
            return Parse(first) ?? remote;
        }

        /// <summary>Builds the rate limiting key for an address.</summary>
        /// <param name="address">The caller's address, if known.</param>
        /// <returns>The key: the IPv4 address, or the IPv6 /64.</returns>
        public static string PartitionKey(IPAddress? address)
        {
            if (address == null)
            {
                return UnknownKey;
            }

            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            if (address.AddressFamily != AddressFamily.InterNetworkV6)
            {
                return address.ToString();
            }

            var bytes = address.GetAddressBytes();
            Array.Clear(bytes, 8, 8);
            return $"{new IPAddress(bytes)}/64";
        }

        /// <summary>Says what kind of address a caller presented.</summary>
        /// <param name="address">The address, if known.</param>
        /// <returns>The kind.</returns>
        public static ClientAddressKind Classify(IPAddress? address)
        {
            if (address == null)
            {
                return ClientAddressKind.Unknown;
            }

            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            if (IPAddress.IsLoopback(address))
            {
                return ClientAddressKind.Loopback;
            }

            return IsPrivate(address) ? ClientAddressKind.Private : ClientAddressKind.Public;
        }

        /// <summary>Reads an address from a forwarding header value, with or without a port.</summary>
        /// <param name="value">One entry of the header, such as <c>203.0.113.7:51234</c>.</param>
        /// <returns>The address, or null when the value is not one.</returns>
        public static IPAddress? Parse(string? value)
        {
            var trimmed = value?.Trim();
            return IPEndPoint.TryParse(trimmed ?? string.Empty, out var endPoint) ? endPoint.Address : null;
        }

        private static bool IsPrivate(IPAddress address)
        {
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                // fc00::/7 unique local, and link-local.
                return (address.GetAddressBytes()[0] & 0xFE) == 0xFC || address.IsIPv6LinkLocal;
            }

            var b = address.GetAddressBytes();
            return b[0] == 10
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) // shared address space, RFC 6598
                || (b[0] == 169 && b[1] == 254);
        }
    }
}
