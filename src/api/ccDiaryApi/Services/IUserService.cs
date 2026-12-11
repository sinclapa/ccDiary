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
    }
}
