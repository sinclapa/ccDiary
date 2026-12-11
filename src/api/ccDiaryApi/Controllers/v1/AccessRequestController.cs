// <copyright file="AccessRequestController.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Controllers.v1
{
    using System.ComponentModel.DataAnnotations;
    using Asp.Versioning;
    using ccDiaryApi.RateLimiting;
    using ccDiaryApi.Services;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.RateLimiting;

    [ApiController]
    [Route("api/v{version:apiVersion}/[controller]/[action]")]
    [ApiVersion("1.0")]
    [AllowAnonymous]
    public class AccessRequestController : ControllerBase
    {
        /// <summary>The longest display name a request may carry.</summary>
        public const int MaxDisplayNameLength = 100;

        /// <summary>The longest address a request may carry; the SMTP path limit.</summary>
        public const int MaxEmailLength = 254;

        private readonly IAccessRequestService _accessRequestService;

        public AccessRequestController(IAccessRequestService accessRequestService)
        {
            _accessRequestService = accessRequestService;
        }

        [HttpPost]
        [EnableRateLimiting(RateLimitPolicies.AccessRequest)]
        public async Task<ActionResult> Submit([FromBody] SubmitAccessRequestBody body)
        {
            try
            {
                // The browser sets Origin on the site's cross-origin call, so it names the site
                // the request came from; the service keeps it only if it is one of ours.
                await _accessRequestService.SubmitAsync(body.displayName, body.email, Request.Headers.Origin.FirstOrDefault());
                return Created(string.Empty, null);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        /// <summary>An anonymous registration request.</summary>
        /// <param name="displayName">The requester's name, shown to admins and used in the invitation.</param>
        /// <param name="email">The address the invitation goes to.</param>
        /// <remarks>Bounded and checked here because anyone can call this endpoint.</remarks>
        public record SubmitAccessRequestBody(
            [Required][MaxLength(MaxDisplayNameLength)] string displayName,
            [Required][EmailAddress][MaxLength(MaxEmailLength)] string email);
    }
}
