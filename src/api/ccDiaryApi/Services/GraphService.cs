// <copyright file="GraphService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using System.Net.Http.Headers;
    using System.Text;
    using System.Text.Json;
    using Microsoft.Identity.Client;

    public class GraphService : IGraphService
    {
        private const string GraphInvitationsEndpoint = "https://graph.microsoft.com/v1.0/invitations";

        private readonly IConfiguration _configuration;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<GraphService> _logger;

        public GraphService(
            IConfiguration configuration,
            IHttpClientFactory httpClientFactory,
            ILogger<GraphService> logger)
        {
            _configuration = configuration;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<string> SendInvitationAsync(string email, string displayName, string? redirectUrl)
        {
            var tenantId = _configuration["Graph:TenantId"];
            var clientId = _configuration["Graph:ClientId"];
            var clientSecret = _configuration["Graph:ClientSecret"];
            redirectUrl ??= _configuration[InviteRedirect.UrlSetting];

            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                _logger.LogWarning("Graph API not configured — skipping invitation.");
                return string.Empty;
            }

            var token = await AcquireTokenAsync(tenantId, clientId, clientSecret);

            // Suppress Graph's built-in email when SMTP is configured so only the
            // branded custom email is sent, not a duplicate from invitations@microsoft.com.
            var smtpConfigured = !string.IsNullOrEmpty(_configuration["Smtp:Host"]);
            var invitation = new
            {
                invitedUserEmailAddress = email,
                invitedUserDisplayName = displayName,
                inviteRedirectUrl = redirectUrl,
                sendInvitationMessage = !smtpConfigured,
                invitedUserMessageInfo = smtpConfigured
                    ? null
                    : (object)new
                    {
                        messageLanguage = "en-US",
                        customizedMessageBody =
                            $"Hi {displayName},\n\n" +
                            $"You have been invited to join {_configuration["Graph:AppDisplayName"] ?? "Cooking Code Diary"}.\n\n" +
                            "Click the link below to accept your invitation and get started.\n\n" +
                            "If you did not request access, you can ignore this email.",
                    },
            };

            var json = JsonSerializer.Serialize(invitation);
            var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await client.PostAsync(
                GraphInvitationsEndpoint,
                new StringContent(json, Encoding.UTF8, "application/json"));

            // Neither response body is logged whole: a success carries the redeem URL, which
            // admits whoever opens it, and both carry the invitee's address. Logs leave the app.
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Graph invitation failed: {Status} {ErrorCode}",
                    response.StatusCode,
                    ReadString(body, "error", "code"));
                throw new InvalidOperationException($"Failed to send Entra invitation: {response.StatusCode}");
            }

            _logger.LogInformation(
                "Entra B2B invitation sent. InvitedUserId={InvitedUserId}",
                ReadString(body, "invitedUser", "id"));

            return ReadString(body, "inviteRedeemUrl") ?? string.Empty;
        }

        /// <summary>Reads a string at a property path in a JSON document, or null when it is absent or unreadable.</summary>
        /// <param name="json">The JSON text.</param>
        /// <param name="path">The property names to descend through.</param>
        /// <returns>The string, or null.</returns>
        internal static string? ReadString(string json, params string[] path)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var element = doc.RootElement;
                foreach (var name in path)
                {
                    if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
                    {
                        return null;
                    }
                }

                return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>Acquires an app-only Graph token with the application's client credentials.</summary>
        /// <param name="tenantId">The tenant to authenticate against.</param>
        /// <param name="clientId">The application's client id.</param>
        /// <param name="clientSecret">The application's client secret.</param>
        /// <returns>The access token.</returns>
        /// <remarks>Virtual so a test can supply a token without calling Entra.</remarks>
        protected virtual async Task<string> AcquireTokenAsync(string tenantId, string clientId, string clientSecret)
        {
            var app = ConfidentialClientApplicationBuilder
                .Create(clientId)
                .WithClientSecret(clientSecret)
                .WithAuthority($"https://login.microsoftonline.com/{tenantId}")
                .Build();

            var result = await app
                .AcquireTokenForClient(["https://graph.microsoft.com/.default"])
                .ExecuteAsync();

            return result.AccessToken;
        }
    }
}
