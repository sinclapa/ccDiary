// <copyright file="ClientAddressReporterTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.RateLimiting
{
    using System.Net;
    using ccDiaryApi.RateLimiting;
    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging;

    [TestClass]
    public class ClientAddressReporterTest
    {
        [TestMethod]
        public void Observe_ReportsEachKindOnce_WithoutTheAddress()
        {
            var logger = new RecordingLogger();
            var reporter = new ClientAddressReporter(logger);

            reporter.Observe(Request("203.0.113.7"));
            reporter.Observe(Request("203.0.113.8"));
            reporter.Observe(Request("10.0.0.4", ("X-Client-IP", "198.51.100.9:50000")));

            Assert.AreEqual(2, logger.Messages.Count);
            StringAssert.Contains(logger.Messages[0], "Public addresses. Forwarding headers: none");
            StringAssert.Contains(logger.Messages[1], "Private addresses. Forwarding headers: X-Client-IP=Public");
            var logged = string.Join("\n", logger.Messages);
            Assert.IsFalse(logged.Contains("203.0.113", StringComparison.Ordinal), logged);
            Assert.IsFalse(logged.Contains("198.51.100", StringComparison.Ordinal), logged);
        }

        [TestMethod]
        public void Observe_ReportsTheAddressTheLimiterCountsAgainst_NotTheHostsLoopback()
        {
            var logger = new RecordingLogger();
            var reporter = new ClientAddressReporter(logger);

            reporter.Observe(Request("127.0.0.1", ("X-Forwarded-For", "127.0.0.1"), ("Client-IP", "203.0.113.9:50000")));

            Assert.AreEqual(1, logger.Messages.Count);
            StringAssert.Contains(logger.Messages[0], "Public addresses. Forwarding headers: X-Forwarded-For=Loopback, Client-IP=Public");
            Assert.IsFalse(logger.Messages[0].Contains("203.0.113", StringComparison.Ordinal), logger.Messages[0]);
        }

        [TestMethod]
        public void DescribeForwardingHeaders_NamesEachHeaderWithTheKindOfItsFirstAddress()
        {
            var headers = new HeaderDictionary
            {
                ["X-Forwarded-For"] = "203.0.113.7:1234, 10.0.0.4",
                ["Client-IP"] = "garbage",
                ["X-Unrelated"] = "203.0.113.7",
            };

            Assert.AreEqual(
                "X-Forwarded-For=Public, Client-IP=Unknown",
                ClientAddressReporter.DescribeForwardingHeaders(headers));
        }

        private static DefaultHttpContext Request(string remoteAddress, params (string Name, string Value)[] headers)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
            foreach (var (name, value) in headers)
            {
                context.Request.Headers[name] = value;
            }

            return context;
        }

        /// <summary>Keeps every formatted log message.</summary>
        private sealed class RecordingLogger : ILogger<ClientAddressReporter>
        {
            public List<string> Messages { get; } = new List<string>();

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Messages.Add(formatter(state, exception));
        }
    }
}
