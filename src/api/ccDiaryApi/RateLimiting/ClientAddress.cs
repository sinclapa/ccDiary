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
    /// The address is the connection's remote address after <c>UseForwardedHeaders</c>, which trusts
    /// <c>X-Forwarded-For</c> from loopback only. Behind the Functions host that header is the host's
    /// own: it forwards with YARP's default transform, which sets the header to the address the host
    /// saw and drops whatever the caller sent, so a caller cannot choose its own key.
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
