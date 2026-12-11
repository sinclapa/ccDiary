// <copyright file="UserService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using System.Net;
    using ccDiaryApi.Data.Model;
    using ccDiaryApi.Data.Storage;
    using global::Azure;
    using global::Azure.Data.Tables;
    using Microsoft.Extensions.Configuration;

    /// <summary>
    /// Application users, keyed by their Entra object id.
    /// </summary>
    /// <remarks>
    /// The row key is the <c>oid</c>, which gives uniqueness for free — replacing the
    /// unique index the relational model needed — and turns
    /// <see cref="GetUserByOidAsync"/> into a point read. That matters because the
    /// middleware calls it on every authenticated request to resolve the caller's role.
    /// </remarks>
    public class UserService : IUserService
    {
        /// <summary>The one column the admin-exists check reads.</summary>
        private static readonly string[] RoleColumn = { "Role" };

        private readonly ITableStore _tables;
        private readonly IConfiguration _configuration;

        /// <summary>Initializes a new instance of the <see cref="UserService"/> class.</summary>
        /// <param name="tables">The table store.</param>
        /// <param name="configuration">The application configuration.</param>
        public UserService(ITableStore tables, IConfiguration configuration)
        {
            _tables = tables;
            _configuration = configuration;
        }

        /// <summary>Gets the stored form of <see cref="AppRole.DiaryAdmin"/>.</summary>
        private static string AdminRoleValue => AppRole.DiaryAdmin.ToStoredValue();

        /// <inheritdoc/>
        public async Task<AppUserDto?> GetUserByOidAsync(string oid)
        {
            var row = await TableJson.GetIfExistsAsync(
                _tables.AppUsers,
                StorageKeys.UserPartition,
                StorageKeys.SanitiseKey(oid));

            return row == null ? null : TableJson.FromEntity<AppUserDto>(row);
        }

        /// <inheritdoc/>
        public async Task<AppUserDto?> GetOrCreateUserAsync(string oid, string email, string displayName)
        {
            var existing = await GetUserByOidAsync(oid);
            if (existing != null)
            {
                return existing;
            }

            var approved = await FindApprovedRequestAsync(email);
            if (approved == null)
            {
                return null;
            }

            // An approval admits one account. The address comes from a token claim that is not a
            // stable identifier, so without this any further account presenting the same address
            // would be granted the role as well. Accounts made before claims were recorded have
            // no claim row, so they are checked for directly.
            if (await EmailHasUserAsync(email) || !await TryClaimEmailAsync(email, oid))
            {
                return null;
            }

            var newUser = new AppUserDto
            {
                UserId = Guid.NewGuid(),
                EntraObjectId = oid,
                DisplayName = displayName,
                Email = email,
                Role = AppRole.DiaryContributor,
                CreatedAt = DateTime.UtcNow,
            };

            await UpsertAsync(newUser);
            return newUser;
        }

        /// <inheritdoc/>
        public async Task SeedBootstrapAdminAsync()
        {
            var objectId = _configuration["BootstrapAdmin:ObjectId"];
            if (string.IsNullOrEmpty(objectId))
            {
                return;
            }

            // The overwhelmingly common case is that this has already been done and the
            // configured administrator is sitting in their own row, so try the point read
            // first: the row key is the oid. Only when that does not settle it is the
            // partition scan worth paying for, on the startup path, on every boot.
            var configured = await GetUserByOidAsync(objectId);
            if (configured?.Role == AppRole.DiaryAdmin)
            {
                return;
            }

            // Small table, and this only runs before the first administrator exists: a
            // partition scan projecting only the Role column is cheaper than maintaining a
            // second index.
            var rows = await TableJson.QueryAsync(
                _tables.AppUsers,
                TableClient.CreateQueryFilter($"PartitionKey eq {StorageKeys.UserPartition}"),
                RoleColumn);

            var adminExists = rows.Any(r =>
                string.Equals(r.GetString("Role"), AdminRoleValue, StringComparison.Ordinal));

            if (adminExists)
            {
                return;
            }

            var email = _configuration["BootstrapAdmin:Email"] ?? string.Empty;
            var displayName = _configuration["BootstrapAdmin:DisplayName"] ?? email;

            await UpsertAsync(new AppUserDto
            {
                UserId = Guid.NewGuid(),
                EntraObjectId = objectId,
                DisplayName = displayName,
                Email = email,
                Role = AppRole.DiaryAdmin,
                CreatedAt = DateTime.UtcNow,
            });
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<AppUserDto>> GetAllAsync()
        {
            var rows = await TableJson.QueryAsync(
                _tables.AppUsers,
                TableClient.CreateQueryFilter($"PartitionKey eq {StorageKeys.UserPartition}"));

            return rows
                .Select(TableJson.FromEntity<AppUserDto>)
                .Where(u => u != null)
                .Select(u => u!)
                .OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <inheritdoc/>
        public async Task<AppUserDto?> GetByIdAsync(Guid userId)
        {
            // Rows are keyed by oid; the id is a broken-out column.
            var rows = await TableJson.QueryAsync(
                _tables.AppUsers,
                TableClient.CreateQueryFilter(
                    $"PartitionKey eq {StorageKeys.UserPartition} and UserId eq {userId.ToString()}"));

            return rows.Count == 0 ? null : TableJson.FromEntity<AppUserDto>(rows[0]);
        }

        /// <inheritdoc/>
        public async Task<AppUserDto> SetRoleAsync(Guid userId, AppRole role, string actingOid)
        {
            var user = await RequireOtherUserAsync(userId, actingOid, "change your own role");
            user.Role = role;
            await UpsertAsync(user);
            return user;
        }

        /// <inheritdoc/>
        public async Task RemoveAsync(Guid userId, string actingOid)
        {
            var user = await RequireOtherUserAsync(userId, actingOid, "remove yourself");

            // The email claim stays: it still ties the address to this account, so if they are
            // approved again it is this account that gets back in, not another with the address.
            // ReleaseEmailAsync lets it go once the account itself has been deleted from Entra.
            await _tables.AppUsers.DeleteEntityAsync(StorageKeys.UserPartition, StorageKeys.SanitiseKey(user.EntraObjectId));
        }

        /// <inheritdoc/>
        public async Task ReleaseEmailAsync(string email, string oid)
        {
            var key = StorageKeys.EmailClaimKey(email);
            var claim = await TableJson.GetIfExistsAsync(_tables.AppUsers, StorageKeys.EmailClaimPartition, key);
            if (claim == null || !string.Equals(claim.GetString("Oid"), oid, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                // Only the claim as read: if another account took the address meanwhile, it stays theirs.
                await _tables.AppUsers.DeleteEntityAsync(StorageKeys.EmailClaimPartition, key, claim.ETag);
            }
            catch (RequestFailedException ex) when (ex.Status is (int)HttpStatusCode.NotFound or (int)HttpStatusCode.PreconditionFailed)
            {
                // Already gone, or no longer this account's.
            }
        }

        /// <summary>
        /// Loads a user an administrator is about to change, refusing their own account: an admin
        /// who demotes or removes themselves could leave nobody able to administer the site, and
        /// refusing it means there is always at least one admin, the one acting.
        /// </summary>
        private async Task<AppUserDto> RequireOtherUserAsync(Guid userId, string actingOid, string action)
        {
            var user = await GetByIdAsync(userId)
                ?? throw new KeyNotFoundException($"User {userId} not found.");

            if (string.Equals(user.EntraObjectId, actingOid, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"You cannot {action}.");
            }

            return user;
        }

        private async Task<AccessRequestDto?> FindApprovedRequestAsync(string email)
        {
            // CreateQueryFilter escapes the interpolated values; building the filter by
            // string concatenation would let an address containing a quote alter it.
            var rows = await TableJson.QueryAsync(
                _tables.AccessRequests,
                TableClient.CreateQueryFilter(
                    $"PartitionKey eq {StorageKeys.RequestPartition} and Status eq {RequestStatus.Approved.ToStoredValue()} and Email eq {email}"));

            return rows.Count == 0 ? null : TableJson.FromEntity<AccessRequestDto>(rows[0]);
        }

        private async Task<bool> EmailHasUserAsync(string email)
        {
            var rows = await TableJson.QueryAsync(
                _tables.AppUsers,
                TableClient.CreateQueryFilter(
                    $"PartitionKey eq {StorageKeys.UserPartition} and Email eq {email}"),
                RoleColumn);

            return rows.Count > 0;
        }

        /// <summary>
        /// Claims an address for one account, atomically.
        /// </summary>
        /// <param name="email">The address being admitted.</param>
        /// <param name="oid">The account claiming it.</param>
        /// <returns>True when this account holds the claim.</returns>
        /// <remarks>
        /// The user row is keyed by oid, so two first sign-ins with different oids would never
        /// collide there, and a check-then-write leaves a gap between them. The claim row is
        /// keyed by the address and only ever inserted: storage accepts the first insert of a key
        /// and refuses every later one, so exactly one account wins however requests interleave.
        /// </remarks>
        private async Task<bool> TryClaimEmailAsync(string email, string oid)
        {
            var key = StorageKeys.EmailClaimKey(email);
            var claim = new TableEntity(StorageKeys.EmailClaimPartition, key)
            {
                { "Oid", oid },
                { "ClaimedAt", DateTime.UtcNow },
                { TableJson.SchemaVersionColumn, TableJson.CurrentSchemaVersion },
            };

            try
            {
                await _tables.AppUsers.AddEntityAsync(claim);
                return true;
            }
            catch (RequestFailedException ex) when (ex.Status == (int)HttpStatusCode.Conflict)
            {
                // Already claimed. It is still this account's when the claim is its own: a retry
                // after the user row itself failed to write.
                var existing = await TableJson.GetIfExistsAsync(_tables.AppUsers, StorageKeys.EmailClaimPartition, key);
                return string.Equals(existing?.GetString("Oid"), oid, StringComparison.Ordinal);
            }
        }

        private async Task UpsertAsync(AppUserDto user)
        {
            var entity = TableJson.ToEntity(
                StorageKeys.UserPartition,
                StorageKeys.SanitiseKey(user.EntraObjectId),
                user,
                e =>
                {
                    e["UserId"] = user.UserId.ToString();
                    e["Email"] = user.Email;
                    e["Role"] = user.Role.ToStoredValue();
                });

            await _tables.AppUsers.UpsertEntityAsync(entity, TableUpdateMode.Replace);
        }
    }
}
