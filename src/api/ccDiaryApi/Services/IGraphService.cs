// <copyright file="IGraphService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    public interface IGraphService
    {
        Task<string> SendInvitationAsync(string email, string displayName, string? redirectUrl);

        /// <summary>
        /// Deletes a user's Entra account if, and only if, it is a guest: a member of the directory
        /// (the tenant's own staff) is never deleted from here.
        /// </summary>
        /// <param name="objectId">The account's object id (the token's <c>oid</c>).</param>
        /// <returns>What became of the account. Never throws for a Graph failure.</returns>
        Task<GuestRemoval> RemoveGuestAsync(string objectId);
    }
}
