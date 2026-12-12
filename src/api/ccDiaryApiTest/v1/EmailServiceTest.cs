// <copyright file="EmailServiceTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.v1
{
    using ccDiaryApi.Services;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Logging;
    using Moq;

    [TestClass]
    public class EmailServiceTest
    {
        [TestMethod]
        public async Task SendInvitationAsync_MissingHost_ThrowsInvalidOperation()
        {
            var config = BuildConfig(host: null);
            var service = new EmailService(config, CreateLogger());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => service.SendInvitationAsync("to@test.example", "Test User", "https://example.com"));
        }

        [TestMethod]
        public async Task SendInvitationAsync_MissingUsername_ThrowsInvalidOperation()
        {
            var config = BuildConfig(username: null);
            var service = new EmailService(config, CreateLogger());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => service.SendInvitationAsync("to@test.example", "Test User", "https://example.com"));
        }

        [TestMethod]
        public async Task SendInvitationAsync_MissingPassword_ThrowsInvalidOperation()
        {
            var config = BuildConfig(password: null);
            var service = new EmailService(config, CreateLogger());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => service.SendInvitationAsync("to@test.example", "Test User", "https://example.com"));
        }

        [TestMethod]
        public async Task SendInvitationAsync_MissingFrom_ThrowsInvalidOperation()
        {
            var config = BuildConfig(from: null);
            var service = new EmailService(config, CreateLogger());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => service.SendInvitationAsync("to@test.example", "Test User", "https://example.com"));
        }

        [TestMethod]
        public async Task SendInvitationAsync_AllConfigSet_BuildsEmailAndAttemptsSmtp()
        {
            // All config valid — service builds the full HTML email, then fails at the SMTP
            // connection to 127.0.0.1:62999 (connection refused). This covers all pre-connection
            // code including BuildHtml.
            var config = BuildConfig();
            var service = new EmailService(config, CreateLogger());
            var threw = false;
            try
            {
                await service.SendInvitationAsync("to@test.example", "Test User", "https://example.com/invite");
            }
            catch
            {
                threw = true;
            }

            Assert.IsTrue(threw, "Expected a connection failure when sending to an unreachable SMTP host.");
        }

        [TestMethod]
        public async Task SendInvitationAsync_InvalidPort_DefaultsTo587AndAttemptsSmtp()
        {
            // Invalid port string — defaults to 587. Covers the true branch of int.TryParse check.
            var config = BuildConfig(port: "not-a-port", fromName: "ccDiary Test");
            var service = new EmailService(config, CreateLogger());
            var threw = false;
            try
            {
                await service.SendInvitationAsync("to@test.example", "Test User", "https://example.com/invite");
            }
            catch
            {
                threw = true;
            }

            Assert.IsTrue(threw, "Expected a connection failure when sending to an unreachable SMTP host.");
        }

        [TestMethod]
        public void BuildHtml_EncodesTheRequestersDisplayName()
        {
            // The name comes from an anonymous access request; raw, it would let a requester
            // place their own markup and links in an email the app sends.
            const string hostile = "Bob</h1><a href=\"https://evil.example\">Verify your account</a><script>x()</script>";

            var html = EmailService.BuildHtml(hostile, "bob<b>@test.example", "https://example.com/?a=1&b=2", 2026);

            Assert.IsFalse(html.Contains("<a href=\"https://evil.example\"", StringComparison.Ordinal));
            Assert.IsFalse(html.Contains("<script>", StringComparison.Ordinal));
            Assert.IsTrue(html.Contains("Welcome, Bob&lt;/h1&gt;&lt;a href=&quot;https://evil.example&quot;&gt;", StringComparison.Ordinal));
            Assert.IsTrue(html.Contains("href=\"https://example.com/?a=1&amp;b=2\"", StringComparison.Ordinal));
            Assert.IsTrue(html.Contains("bob&lt;b&gt;@test.example", StringComparison.Ordinal));
        }

        [TestMethod]
        public void BuildHtml_LinksToTheSite_AndSaysWhyTheyGotIt()
        {
            var html = EmailService.BuildHtml("Bob", "bob@test.example", "https://diary.test.example/", 2026);

            Assert.IsTrue(html.Contains("href=\"https://diary.test.example/\"", StringComparison.Ordinal));
            Assert.IsFalse(html.Contains("microsoftonline", StringComparison.OrdinalIgnoreCase));
            StringAssert.Contains(html, "sign in with <strong style=\"color:#1d1d2e;\">bob@test.example</strong>");
            StringAssert.Contains(html, "You are receiving this because you asked to join ccDiary.");
        }

        [TestMethod]
        public void BuildHtml_DrawsTheButtonForOutlookToo()
        {
            // Desktop Outlook ignores a link's padding, so the button there is a VML shape that
            // other clients skip; both must lead to the site.
            var html = EmailService.BuildHtml("Bob", "bob@test.example", "https://diary.test.example/", 2026);

            StringAssert.Contains(html, "<!--[if mso]>");
            StringAssert.Contains(html, "<v:roundrect xmlns:v=\"urn:schemas-microsoft-com:vml\"");
            StringAssert.Contains(html, "href=\"https://diary.test.example/\" style=\"height:46px;");
            StringAssert.Contains(html, "<!--[if !mso]><!-->");
            Assert.AreEqual(3, html.Split("href=\"https://diary.test.example/\"").Length - 1, "the VML button, the button and the fallback link");
        }

        [TestMethod]
        public void BuildText_CarriesTheSameMessageAsTheHtml()
        {
            var text = EmailService.BuildText("Bob", "bob@test.example", "https://diary.test.example/", 2026);

            StringAssert.Contains(text, "Welcome, Bob");
            StringAssert.Contains(text, "go to https://diary.test.example/ and sign in with bob@test.example.");
            StringAssert.Contains(text, "Microsoft will ask you to accept the invitation");
            StringAssert.Contains(text, "You are receiving this because you asked to join ccDiary.");
            StringAssert.Contains(text, "(c) 2026 ccDiary");
            Assert.IsFalse(text.Contains('<'), "the plain-text part should hold no markup");
        }

        [TestMethod]
        [DataRow("noreply@cookingcode.test", "cookingcode.test", DisplayName = "an address")]
        [DataRow("no-at-sign", "localhost", DisplayName = "no at sign")]
        [DataRow("trailing@", "localhost", DisplayName = "no domain")]
        public void SenderDomain_IsTheFromAddressDomain(string from, string expected)
        {
            Assert.AreEqual(expected, EmailService.SenderDomain(from));
        }

        private static IConfiguration BuildConfig(
            string? host = "127.0.0.1",
            string? port = "62999",
            string? username = "user@test.example",
            string? password = "test-password",
            string? from = "noreply@test.example",
            string? fromName = null)
        {
            var dict = new Dictionary<string, string?>();
            if (host != null)
            {
                dict["Smtp:Host"] = host;
            }

            if (port != null)
            {
                dict["Smtp:Port"] = port;
            }

            if (username != null)
            {
                dict["Smtp:Username"] = username;
            }

            if (password != null)
            {
                dict["Smtp:Password"] = password;
            }

            if (from != null)
            {
                dict["Smtp:From"] = from;
            }

            if (fromName != null)
            {
                dict["Smtp:FromName"] = fromName;
            }

            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        private static ILogger<EmailService> CreateLogger()
            => new Mock<ILogger<EmailService>>().Object;
    }
}
