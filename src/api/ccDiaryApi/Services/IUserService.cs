// <copyright file="IUserService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using ccDiaryApi.Data.Model;

    public interface IUserService
    {
        Task<AppUserDto?> GetUserByOidAsync(string oid);

        Task<AppUserDto?> GetOrCreateUserAsync(string oid, string email, string displayName);

        Task SeedBootstrapAdminAsync();

        /// <summary>Every user, by name.</summary>
        /// <returns>The users.</returns>
        Task<IReadOnlyList<AppUserDto>> GetAllAsync();

        /// <summary>Finds a user by their id.</summary>
        /// <param name="userId">The user's id.</param>
        /// <returns>The user, or null.</returns>
        Task<AppUserDto?> GetByIdAsync(Guid userId);

        /// <summary>Gives a user another role.</summary>
        /// <param name="userId">The user's id.</param>
        /// <param name="role">The new role.</param>
        /// <param name="actingOid">The administrator making the change, who may not change their own role.</param>
        /// <returns>The updated user.</returns>
        Task<AppUserDto> SetRoleAsync(Guid userId, AppRole role, string actingOid);

        /// <summary>Removes a user, taking away their role. Their diaries stay.</summary>
        /// <param name="userId">The user's id.</param>
        /// <param name="actingOid">The administrator removing them, who may not remove themselves.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        Task RemoveAsync(Guid userId, string actingOid);

        /// <summary>
        /// Lets an address be admitted with another account, once the account that held it has been
        /// deleted from Entra: a returning person is invited afresh and signs in with a new oid.
        /// Does nothing when the address is held by some other account.
        /// </summary>
        /// <param name="email">The address.</param>
        /// <param name="oid">The deleted account, which must be the one holding the address.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        Task ReleaseEmailAsync(string email, string oid);
    }
}
