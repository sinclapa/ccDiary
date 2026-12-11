// <copyright file="IEmailService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    public interface IEmailService
    {
        /// <summary>Emails someone whose access request was approved.</summary>
        /// <param name="toEmail">Their address.</param>
        /// <param name="toName">Their name, as they gave it.</param>
        /// <param name="signInUrl">Where the email's button takes them: the site, where signing in accepts the invitation.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        Task SendInvitationAsync(string toEmail, string toName, string signInUrl);
    }
}
