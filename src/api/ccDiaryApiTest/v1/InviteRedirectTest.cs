// <copyright file="InviteRedirectTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.v1
{
    using ccDiaryApi.Services;
    using Microsoft.Extensions.Configuration;

    [TestClass]
    public class InviteRedirectTest
    {
        private const string Site = "https://purple-wave-0565cac03.6.azurestaticapps.net/";

        [TestMethod]
        [DataRow("https://purple-wave-0565cac03.6.azurestaticapps.net", "https://purple-wave-0565cac03.6.azurestaticapps.net", DisplayName = "the site itself")]
        [DataRow("https://PURPLE-WAVE-0565CAC03.6.azurestaticapps.net", "https://purple-wave-0565cac03.6.azurestaticapps.net", DisplayName = "in another case")]
        [DataRow("https://purple-wave-0565cac03-179.westeurope.6.azurestaticapps.net", "https://purple-wave-0565cac03-179.westeurope.6.azurestaticapps.net", DisplayName = "a pull-request preview, as Azure names it")]
        [DataRow("https://purple-wave-0565cac03-178.6.azurestaticapps.net", "https://purple-wave-0565cac03-178.6.azurestaticapps.net", DisplayName = "a preview without the region")]
        [DataRow("https://diary.test.example", "https://diary.test.example", DisplayName = "a listed custom domain")]
        [DataRow("https://other.test.example", "https://other.test.example", DisplayName = "a second listed domain")]
        [DataRow("http://localhost:8080", "http://localhost:8080", DisplayName = "a listed local site, port kept")]
        public void AllowedOrigin_KeepsTheEnvironmentsOwnSites(string origin, string expected)
        {
            Assert.AreEqual(expected, InviteRedirect.AllowedOrigin(origin, Config()));
        }

        [TestMethod]
        [DataRow(null, DisplayName = "no origin")]
        [DataRow("", DisplayName = "empty")]
        [DataRow("null", DisplayName = "the opaque origin a sandboxed page sends")]
        [DataRow("not a url", DisplayName = "not a URL")]
        [DataRow("ftp://purple-wave-0565cac03.6.azurestaticapps.net", DisplayName = "another scheme")]
        [DataRow("http://purple-wave-0565cac03.6.azurestaticapps.net", DisplayName = "the site over plain HTTP")]
        [DataRow("https://user@purple-wave-0565cac03.6.azurestaticapps.net", DisplayName = "with a user name")]
        [DataRow("https://phish.test.example", DisplayName = "someone else's site")]
        [DataRow("https://purple-wave-0565cac03.6.azurestaticapps.net.phish.test.example", DisplayName = "the site's name as a prefix")]
        [DataRow("https://evil-purple-wave-0565cac03.6.azurestaticapps.net", DisplayName = "the site's name as a suffix")]
        [DataRow("https://purple-wave-0565cac03-.6.azurestaticapps.net", DisplayName = "an empty preview name")]
        [DataRow("https://purple-wave-0565cac03-a-b.6.azurestaticapps.net", DisplayName = "a preview name with a hyphen")]
        [DataRow("https://purple-wave-0565cac03-178.7.azurestaticapps.net", DisplayName = "a preview in another region")]
        [DataRow("https://purple-wave-0565cac03-179.west.europe.6.azurestaticapps.net", DisplayName = "a preview with an extra label")]
        [DataRow("https://purple-wave-0565cac03-179..6.azurestaticapps.net", DisplayName = "a preview with an empty label")]
        [DataRow("https://purple-wave-0565cac03-179.phish.test.example", DisplayName = "a preview's name on another domain")]
        [DataRow("https://purple-wave-0565cac03-178.6.azurestaticapps.net:8443", DisplayName = "a preview on another port")]
        [DataRow("http://purple-wave-0565cac03-178.6.azurestaticapps.net", DisplayName = "a preview over plain HTTP")]
        [DataRow("https://diary.test.example-178", DisplayName = "a custom domain has no previews")]
        [DataRow("https://localhost:8080", DisplayName = "a listed site under another scheme")]
        public void AllowedOrigin_RefusesEverythingElse(string? origin)
        {
            Assert.IsNull(InviteRedirect.AllowedOrigin(origin, Config()));
        }

        [TestMethod]
        public void AllowedOrigin_WithNothingConfigured_RefusesEverything()
        {
            var empty = new ConfigurationBuilder().Build();

            Assert.IsNull(InviteRedirect.AllowedOrigin("https://purple-wave-0565cac03.6.azurestaticapps.net", empty));
        }

        [TestMethod]
        public void AllowedOrigin_IgnoresAPlaceholderSetting()
        {
            var placeholder = Config(url: "OVERRIDE_VIA_ENVIRONMENT_VARIABLES", origins: null);

            Assert.IsNull(InviteRedirect.AllowedOrigin("https://purple-wave-0565cac03.6.azurestaticapps.net", placeholder));
        }

        [TestMethod]
        [DataRow("https://purple-wave-0565cac03-178.6.azurestaticapps.net", "https://purple-wave-0565cac03-178.6.azurestaticapps.net/", DisplayName = "the site asked from, at its root")]
        [DataRow("https://phish.test.example", Site, DisplayName = "the configured site instead of a foreign one")]
        [DataRow(null, Site, DisplayName = "the configured site when unknown")]
        public void Target_IsTheRequestingSiteOrTheConfiguredOne(string? requestedFrom, string expected)
        {
            Assert.AreEqual(expected, InviteRedirect.Target(requestedFrom, Config()));
        }

        private static IConfiguration Config(string? url = Site, string? origins = " https://diary.test.example ; https://other.test.example,http://localhost:8080 ") =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [InviteRedirect.UrlSetting] = url,
                    [InviteRedirect.OriginsSetting] = origins,
                })
                .Build();
    }
}
