// <copyright file="IAccessRequestService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using ccDiaryApi.Data.Model;

    public interface IAccessRequestService
    {
        Task SubmitAsync(string displayName, string email, string? origin = null);

        Task<IEnumerable<AccessRequestDto>> GetPendingAsync();

        Task<IEnumerable<AccessRequestDto>> GetAllAsync();

        Task<string?> ApproveAsync(Guid requestId, string adminOid);

        Task DeclineAsync(Guid requestId, string adminOid);

        Task<string?> ResendInvitationAsync(Guid requestId);

        Task DeleteAsync(Guid requestId);

        /// <summary>
        /// Moves every approved request for an address to Declined, so a removed user is not
        /// admitted again on their next sign-in.
        /// </summary>
        /// <param name="email">The address, exactly as the user's record holds it.</param>
        /// <param name="adminOid">The administrator removing the user.</param>
        /// <returns>How many requests were changed.</returns>
        Task<int> RevokeApprovalsAsync(string email, string adminOid);
    }
}
