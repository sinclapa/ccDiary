// <copyright file="GraphService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using System.Net;
    using System.Net.Http.Headers;
    using System.Text;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using Microsoft.Identity.Client;

    public class GraphService : IGraphService
    {
        private const string GraphInvitationsEndpoint = "https://graph.microsoft.com/v1.0/invitations";
        private const string GraphUsersEndpoint = "https://graph.microsoft.com/v1.0/users/";

        // Anything shaped like an address. Graph's error messages sometimes quote the invitee's.
        private static readonly Regex EmailAddress = new Regex(
            @"[^\s@""'<>]+@[^\s@""'<>]+",
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100));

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

            redirectUrl = GraphRedirect(redirectUrl, tenantId);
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
                // Graph's message says why (a member already, a bad redirect URL...); its code alone
                // is often just "BadRequest". Any address in it is masked before it leaves the app.
                _logger.LogError(
                    "Graph invitation failed: {Status} {ErrorCode} {ErrorMessage}",
                    response.StatusCode,
                    ReadString(body, "error", "code"),
                    MaskAddresses(ReadString(body, "error", "message")));
                throw new InvalidOperationException($"Failed to send Entra invitation: {response.StatusCode}");
            }

            _logger.LogInformation(
                "Entra B2B invitation sent. InvitedUserId={InvitedUserId}",
                ReadString(body, "invitedUser", "id"));

            return ReadString(body, "inviteRedeemUrl") ?? string.Empty;
        }

        /// <inheritdoc/>
        public async Task<GuestRemoval> RemoveGuestAsync(string objectId)
        {
            var tenantId = _configuration["Graph:TenantId"];
            var clientId = _configuration["Graph:ClientId"];
            var clientSecret = _configuration["Graph:ClientSecret"];

            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                _logger.LogWarning("Graph API not configured — leaving the Entra account in place.");
                return GuestRemoval.NotConfigured;
            }

            // Every Entra object id is a GUID. Parsing it also keeps anything else out of the URL.
            if (!Guid.TryParse(objectId, out var id))
            {
                return GuestRemoval.NotFound;
            }

            try
            {
                var token = await AcquireTokenAsync(tenantId, clientId, clientSecret);
                var client = _httpClientFactory.CreateClient();
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                var userUrl = GraphUsersEndpoint + id.ToString("D");

                // Look before deleting: the app's Graph permission could delete a member account too,
                // and only the guests this app invited are its to remove.
                using var lookup = await client.GetAsync(userUrl + "?$select=userType");
                var body = await lookup.Content.ReadAsStringAsync();
                if (lookup.StatusCode == HttpStatusCode.NotFound)
                {
                    return GuestRemoval.NotFound;
                }

                if (!lookup.IsSuccessStatusCode)
                {
                    LogGraphFailure("look-up", lookup.StatusCode, body);
                    return GuestRemoval.Failed;
                }

                if (!string.Equals(ReadString(body, "userType"), "Guest", StringComparison.Ordinal))
                {
                    _logger.LogInformation("Entra account {ObjectId} is a member, not a guest; left in place.", id);
                    return GuestRemoval.NotGuest;
                }

                using var delete = await client.DeleteAsync(userUrl);
                if (delete.StatusCode == HttpStatusCode.NotFound)
                {
                    return GuestRemoval.NotFound;
                }

                if (!delete.IsSuccessStatusCode)
                {
                    LogGraphFailure("deletion", delete.StatusCode, await delete.Content.ReadAsStringAsync());
                    return GuestRemoval.Failed;
                }

                _logger.LogInformation("Entra guest account {ObjectId} deleted.", id);
                return GuestRemoval.Removed;
            }
            catch (Exception ex) when (ex is MsalException or HttpRequestException or TaskCanceledException)
            {
                _logger.LogError(ex, "Entra guest deletion failed for {ObjectId}.", id);
                return GuestRemoval.Failed;
            }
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

        /// <summary>
        /// The redirect to give Graph: the site, unless Graph would refuse it. Graph rejects a local
        /// or plain-http address ("The invite redirect URL field is invalid"), which is what a local
        /// run has, so those go to the tenant's My Apps page instead. The invitation email links to
        /// the site itself, so this only matters to someone who accepts through Microsoft's own link.
        /// </summary>
        /// <param name="url">The site the invitee should land on, or null.</param>
        /// <param name="tenantId">The tenant the invitation is from.</param>
        /// <returns>A redirect URL Graph accepts.</returns>
        internal static string GraphRedirect(string? url, string tenantId)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && !uri.IsLoopback
                ? url!
                : $"https://myapps.microsoft.com/?tenantid={Uri.EscapeDataString(tenantId)}";
        }

        /// <summary>Replaces anything shaped like an email address, so a message can be logged.</summary>
        /// <param name="text">The text, or null.</param>
        /// <returns>The text with each address replaced by a placeholder, or null.</returns>
        internal static string? MaskAddresses(string? text)
        {
            if (text is null)
            {
                return null;
            }

            try
            {
                return EmailAddress.Replace(text, "<address>");
            }
            catch (RegexMatchTimeoutException)
            {
                return "<message withheld>";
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

        private void LogGraphFailure(string step, HttpStatusCode status, string body)
        {
            _logger.LogError(
                "Graph guest {Step} failed: {Status} {ErrorCode} {ErrorMessage}",
                step,
                status,
                ReadString(body, "error", "code"),
                MaskAddresses(ReadString(body, "error", "message")));
        }
    }
}
