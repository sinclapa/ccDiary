// <copyright file="AccessRequestService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using ccDiaryApi.Data.Model;
    using ccDiaryApi.Data.Storage;
    using global::Azure.Data.Tables;

    /// <summary>
    /// Registration requests and the invitation flow around them.
    /// </summary>
    /// <remarks>
    /// Rows sit in one constant partition with <c>Status</c> broken out as a column,
    /// rather than partitioned by status. Status is mutable, and using it as the
    /// partition key would make every approval a cross-partition write-then-delete that
    /// cannot be transactional. A constant partition keeps the status filter server-side
    /// and each transition a single atomic upsert.
    /// </remarks>
    public class AccessRequestService : IAccessRequestService
    {
        /// <summary>The UI route the invitation email opens (<c>src/ui/src/pages/welcome.vue</c>).</summary>
        internal const string WelcomePage = "welcome";

        private readonly ITableStore _tables;
        private readonly IUserService _userService;
        private readonly IGraphService _graphService;
        private readonly IEmailService? _emailService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AccessRequestService> _logger;

        /// <summary>Initializes a new instance of the <see cref="AccessRequestService"/> class.</summary>
        /// <param name="tables">The table store.</param>
        /// <param name="userService">Used to resolve the acting administrator.</param>
        /// <param name="graphService">Sends the Entra invitation.</param>
        /// <param name="configuration">Says which sites an invitation may land on.</param>
        /// <param name="logger">The logger.</param>
        /// <param name="emailService">Optional email sender.</param>
        public AccessRequestService(
            ITableStore tables,
            IUserService userService,
            IGraphService graphService,
            IConfiguration configuration,
            ILogger<AccessRequestService> logger,
            IEmailService? emailService = null)
        {
            _tables = tables;
            _userService = userService;
            _graphService = graphService;
            _configuration = configuration;
            _logger = logger;
            _emailService = emailService;
        }

        /// <inheritdoc/>
        public async Task SubmitAsync(string displayName, string email, string? origin = null)
        {
            var pending = await QueryAsync(
                TableClient.CreateQueryFilter(
                    $"PartitionKey eq {StorageKeys.RequestPartition} and Status eq {RequestStatus.Pending.ToStoredValue()} and Email eq {email}"));

            if (pending.Count > 0)
            {
                throw new InvalidOperationException("A pending request already exists for this email address.");
            }

            var requestedFrom = InviteRedirect.AllowedOrigin(origin, _configuration);
            if (requestedFrom == null && !string.IsNullOrWhiteSpace(origin))
            {
                // Says why an invitation lands on the configured site rather than the one the
                // request came from. An origin is a site, not a person; it is capped because
                // anyone can send one.
                _logger.LogWarning(
                    "Access request came from {Origin}, which is not one of this environment's sites; its invitation will land on the configured site.",
                    origin.Length > 200 ? origin[..200] : origin);
            }

            await UpsertAsync(new AccessRequestDto
            {
                AccessRequestId = Guid.NewGuid(),
                DisplayName = displayName,
                Email = email,
                Status = RequestStatus.Pending,
                RequestedAt = DateTime.UtcNow,
                RequestedFrom = requestedFrom,
            });
        }

        /// <inheritdoc/>
        public async Task<IEnumerable<AccessRequestDto>> GetPendingAsync()
        {
            var requests = await QueryAsync(
                TableClient.CreateQueryFilter(
                    $"PartitionKey eq {StorageKeys.RequestPartition} and Status eq {RequestStatus.Pending.ToStoredValue()}"));

            return requests.OrderBy(r => r.RequestedAt).ToList();
        }

        /// <inheritdoc/>
        public async Task<IEnumerable<AccessRequestDto>> GetAllAsync()
        {
            var requests = await QueryAsync(
                TableClient.CreateQueryFilter($"PartitionKey eq {StorageKeys.RequestPartition}"));

            return requests.OrderBy(r => r.RequestedAt).ToList();
        }

        // The email links to the site, not to Microsoft's redeem URL. A message from the app's own
        // domain whose only link is a Microsoft sign-in page looks like credential phishing, and
        // Outlook filed it as junk although SPF, DKIM and DMARC all passed. The site signs in through
        // the tenant's own authority, which accepts a pending invitation on the way (just-in-time
        // redemption), so the link does the same job. The redeem URL is still kept on the request for
        // the admin page to copy, and is the fallback when no site is configured.

        /// <inheritdoc/>
        public async Task<string?> ApproveAsync(Guid requestId, string adminOid)
        {
            var request = await RequireAsync(requestId);
            var admin = await RequireAdminAsync(adminOid);

            request.Status = RequestStatus.Approved;
            request.ProcessedAt = DateTime.UtcNow;
            request.ProcessedByUserId = admin.UserId;
            await UpsertAsync(request);

            // Land the invitee on the site they asked from (a preview, say, or the custom domain)
            // rather than the one configured for the whole environment.
            var site = InviteRedirect.Target(request.RequestedFrom, _configuration);
            var redeemUrl = await _graphService.SendInvitationAsync(request.Email, request.DisplayName, site);

            if (!string.IsNullOrEmpty(redeemUrl))
            {
                request.InviteRedeemUrl = redeemUrl;
                await UpsertAsync(request);
            }

            if (!string.IsNullOrEmpty(redeemUrl) && _emailService != null)
            {
                try
                {
                    await _emailService.SendInvitationAsync(request.Email, request.DisplayName, EmailLink(site, redeemUrl));
                }
                catch (Exception ex)
                {
                    // The request id, not the address: logs leave the app.
                    _logger.LogError(ex, "Failed to send invitation email for request {RequestId}; the Entra invite succeeded, so share its link by hand.", requestId);
                }
            }
            else if (_emailService == null)
            {
                _logger.LogWarning("Email service not configured — invitation email not sent for request {RequestId}.", requestId);
            }

            return string.IsNullOrEmpty(redeemUrl) ? null : redeemUrl;
        }

        /// <inheritdoc/>
        public async Task DeclineAsync(Guid requestId, string adminOid)
        {
            var request = await RequireAsync(requestId);
            var admin = await RequireAdminAsync(adminOid);

            request.Status = RequestStatus.Declined;
            request.ProcessedAt = DateTime.UtcNow;
            request.ProcessedByUserId = admin.UserId;

            await UpsertAsync(request);
        }

        /// <inheritdoc/>
        public async Task DeleteAsync(Guid requestId)
        {
            var request = await RequireAsync(requestId);

            if (request.Status == RequestStatus.Pending)
            {
                throw new InvalidOperationException("Pending requests cannot be deleted. Approve or decline first.");
            }

            await _tables.AccessRequests.DeleteEntityAsync(
                StorageKeys.RequestPartition,
                RowKey(requestId));
        }

        /// <inheritdoc/>
        public async Task<string?> ResendInvitationAsync(Guid requestId)
        {
            var request = await RequireAsync(requestId);

            if (string.IsNullOrEmpty(request.InviteRedeemUrl))
            {
                return null;
            }

            if (_emailService != null)
            {
                var site = InviteRedirect.Target(request.RequestedFrom, _configuration);
                await _emailService.SendInvitationAsync(request.Email, request.DisplayName, EmailLink(site, request.InviteRedeemUrl));
            }
            else
            {
                _logger.LogWarning("Email service not configured — resend invitation email not sent for request {RequestId}.", requestId);
            }

            return request.InviteRedeemUrl;
        }

        /// <inheritdoc/>
        public async Task<int> RevokeApprovalsAsync(string email, string adminOid)
        {
            var admin = await RequireAdminAsync(adminOid);

            // The same match UserService uses to admit someone on first sign-in, so whatever
            // would let them back in is exactly what is changed here.
            var approved = await QueryAsync(
                TableClient.CreateQueryFilter(
                    $"PartitionKey eq {StorageKeys.RequestPartition} and Status eq {RequestStatus.Approved.ToStoredValue()} and Email eq {email}"));

            foreach (var request in approved)
            {
                request.Status = RequestStatus.Declined;
                request.ProcessedAt = DateTime.UtcNow;
                request.ProcessedByUserId = admin.UserId;
                await UpsertAsync(request);
            }

            return approved.Count;
        }

        /// <summary>
        /// The site's welcome page, which exists to put one obvious Sign in button in front of the
        /// invitee; Microsoft's redeem URL when no site is configured.
        /// </summary>
        /// <param name="site">The site the invitee asked from, if known.</param>
        /// <param name="redeemUrl">Microsoft's redeem URL for the invitation.</param>
        /// <returns>The link for the email's button.</returns>
        internal static string EmailLink(string? site, string redeemUrl) =>
            string.IsNullOrEmpty(site) ? redeemUrl : site.TrimEnd('/') + "/" + WelcomePage;

        private static string RowKey(Guid requestId) => requestId.ToString("N");

        private async Task<List<AccessRequestDto>> QueryAsync(string filter)
        {
            var rows = await TableJson.QueryAsync(_tables.AccessRequests, filter);
            return rows
                .Select(TableJson.FromEntity<AccessRequestDto>)
                .Where(r => r != null)
                .Select(r => r!)
                .ToList();
        }

        private async Task<AccessRequestDto> RequireAsync(Guid requestId)
        {
            var row = await TableJson.GetIfExistsAsync(
                _tables.AccessRequests,
                StorageKeys.RequestPartition,
                RowKey(requestId));

            var request = row == null ? null : TableJson.FromEntity<AccessRequestDto>(row);
            return request ?? throw new KeyNotFoundException($"Access request {requestId} not found.");
        }

        private async Task<AppUserDto> RequireAdminAsync(string adminOid)
        {
            return await _userService.GetUserByOidAsync(adminOid)
                ?? throw new InvalidOperationException("Admin user not found.");
        }

        private async Task UpsertAsync(AccessRequestDto request)
        {
            var entity = TableJson.ToEntity(
                StorageKeys.RequestPartition,
                RowKey(request.AccessRequestId),
                request,
                e =>
                {
                    e["Status"] = request.Status.ToStoredValue();
                    e["Email"] = request.Email;
                    e["RequestedAt"] = request.RequestedAt;
                });

            await _tables.AccessRequests.UpsertEntityAsync(entity, TableUpdateMode.Replace);
        }
    }
}
