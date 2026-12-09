// <copyright file="ClientAddressTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.RateLimiting
{
    using System.Net;
    using ccDiaryApi.RateLimiting;
    using Microsoft.AspNetCore.Http;

    [TestClass]
    public class ClientAddressTest
    {
        [TestMethod]
        public void PartitionKey_KeysAnIPv4CallerByItsAddress()
        {
            Assert.AreEqual("203.0.113.7", ClientAddress.PartitionKey(IPAddress.Parse("203.0.113.7")));
            Assert.AreEqual("203.0.113.7", ClientAddress.PartitionKey(IPAddress.Parse("::ffff:203.0.113.7")));
        }

        [TestMethod]
        public void PartitionKey_KeysAnIPv6CallerByItsSlash64()
        {
            // One subscriber holds a whole /64; rotating the low bits must not buy a fresh allowance.
            var a = ClientAddress.PartitionKey(IPAddress.Parse("2001:db8:1:2:aaaa:bbbb:cccc:dddd"));
            var b = ClientAddress.PartitionKey(IPAddress.Parse("2001:db8:1:2::1"));
            var other = ClientAddress.PartitionKey(IPAddress.Parse("2001:db8:1:3::1"));

            Assert.AreEqual("2001:db8:1:2::/64", a);
            Assert.AreEqual(a, b);
            Assert.AreNotEqual(a, other);
        }

        [TestMethod]
        public void PartitionKey_SharesOneKeyAmongCallersWithNoAddress()
        {
            Assert.AreEqual(ClientAddress.UnknownKey, ClientAddress.PartitionKey(null));
        }

        [TestMethod]
        [DataRow("127.0.0.1", "203.0.113.7:51234", "203.0.113.7", DisplayName = "the host's request: the platform's header")]
        [DataRow("::1", "2001:db8::1", "2001:db8::1", DisplayName = "IPv6 loopback")]
        [DataRow("::ffff:127.0.0.1", "203.0.113.7", "203.0.113.7", DisplayName = "mapped loopback")]
        [DataRow("127.0.0.1", "203.0.113.7, 10.0.0.1", "203.0.113.7", DisplayName = "first entry only")]
        [DataRow("127.0.0.1", null, "127.0.0.1", DisplayName = "no header")]
        [DataRow("127.0.0.1", "unknown", "127.0.0.1", DisplayName = "no address in the header")]
        [DataRow("198.51.100.4", "203.0.113.7", "198.51.100.4", DisplayName = "a direct caller's header is ignored")]
        [DataRow(null, "203.0.113.7", null, DisplayName = "no connection address")]
        public void Resolve_TrustsThePlatformHeaderOnlyFromLoopback(string? remote, string? header, string? expected)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = remote == null ? null : IPAddress.Parse(remote);
            if (header != null)
            {
                context.Request.Headers[ClientAddress.PlatformClientHeader] = header;
            }

            Assert.AreEqual(expected, ClientAddress.Resolve(context)?.ToString());
        }

        [TestMethod]
        [DataRow(null, ClientAddressKind.Unknown)]
        [DataRow("127.0.0.1", ClientAddressKind.Loopback)]
        [DataRow("::1", ClientAddressKind.Loopback)]
        [DataRow("10.0.0.4", ClientAddressKind.Private)]
        [DataRow("172.16.0.1", ClientAddressKind.Private)]
        [DataRow("172.31.255.255", ClientAddressKind.Private)]
        [DataRow("192.168.1.1", ClientAddressKind.Private)]
        [DataRow("100.64.0.1", ClientAddressKind.Private)]
        [DataRow("169.254.130.1", ClientAddressKind.Private)]
        [DataRow("fd00::1", ClientAddressKind.Private)]
        [DataRow("fe80::1", ClientAddressKind.Private)]
        [DataRow("::ffff:10.0.0.4", ClientAddressKind.Private)]
        [DataRow("172.32.0.1", ClientAddressKind.Public)]
        [DataRow("100.128.0.1", ClientAddressKind.Public)]
        [DataRow("203.0.113.7", ClientAddressKind.Public)]
        [DataRow("2001:db8::1", ClientAddressKind.Public)]
        public void Classify_SaysWhatKindOfAddressACallerPresented(string? address, ClientAddressKind expected)
        {
            Assert.AreEqual(expected, ClientAddress.Classify(address == null ? null : IPAddress.Parse(address)));
        }

        [TestMethod]
        [DataRow("203.0.113.7", "203.0.113.7")]
        [DataRow(" 203.0.113.7:51234 ", "203.0.113.7")]
        [DataRow("[2001:db8::1]:443", "2001:db8::1")]
        [DataRow("2001:db8::1", "2001:db8::1")]
        [DataRow("unknown", null)]
        [DataRow("", null)]
        [DataRow(null, null)]
        public void Parse_ReadsAnAddressWithOrWithoutAPort(string? value, string? expected)
        {
            Assert.AreEqual(expected, ClientAddress.Parse(value)?.ToString());
        }
    }
}
