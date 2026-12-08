// <copyright file="ClientAddressTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.RateLimiting
{
    using System.Net;
    using ccDiaryApi.RateLimiting;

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
