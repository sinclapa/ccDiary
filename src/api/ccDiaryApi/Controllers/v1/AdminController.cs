// <copyright file="AdminController.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Controllers.v1
{
    using Asp.Versioning;
    using ccDiaryApi.Data.Model;
    using ccDiaryApi.Extensions;
    using ccDiaryApi.Services;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;

    [ApiController]
    [Route("api/v{version:apiVersion}/[controller]/[action]")]
    [ApiVersion("1.0")]
    [Authorize(Policy = "DiaryAdmin")]
    public class AdminController : ControllerBase
    {
        private readonly IAccessRequestService _accessRequestService;
        private readonly IUserService _userService;
        private readonly IGraphService _graphService;

        public AdminController(IAccessRequestService accessRequestService, IUserService userService, IGraphService graphService)
        {
            _accessRequestService = accessRequestService;
            _userService = userService;
            _graphService = graphService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<AppUserDto>>> Users()
        {
            return Ok(await _userService.GetAllAsync());
        }

        [HttpPut]
        [Route("{userId:guid}")]
        public async Task<ActionResult<AppUserDto>> SetRole(Guid userId, [FromBody] SetRoleBody body)
        {
            var adminOid = User.GetOid();
            if (string.IsNullOrEmpty(adminOid))
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _userService.SetRoleAsync(userId, body.role!.Value, adminOid));
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpDelete]
        [Route("{userId:guid}")]
        public async Task<ActionResult> RemoveUser(Guid userId)
        {
            var adminOid = User.GetOid();
            if (string.IsNullOrEmpty(adminOid))
            {
                return Unauthorized();
            }

            var user = await _userService.GetByIdAsync(userId);
            if (user == null)
            {
                return NotFound();
            }

            if (string.Equals(user.EntraObjectId, adminOid, StringComparison.Ordinal))
            {
                return BadRequest(new { message = "You cannot remove yourself." });
            }

            // Approvals first: with the user row gone, an approval still standing would admit
            // them again the next time they sign in.
            await _accessRequestService.RevokeApprovalsAsync(user.Email, adminOid);
            await _userService.RemoveAsync(userId, adminOid);

            // Then their guest account in Entra. A failure there does not undo the removal: they
            // have already lost access, and the page tells the admin the account is still there.
            var entraAccount = await _graphService.RemoveGuestAsync(user.EntraObjectId);
            if (entraAccount is GuestRemoval.Removed or GuestRemoval.NotFound)
            {
                // The account is gone, so if they are approved again they will sign in with a new
                // one; the address must not stay tied to the old.
                await _userService.ReleaseEmailAsync(user.Email, user.EntraObjectId);
            }

            return Ok(new RemoveUserResult(entraAccount));
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<AccessRequestDto>>> Requests()
        {
            var requests = await _accessRequestService.GetAllAsync();
            return Ok(requests);
        }

        [HttpPut]
        [Route("{requestId:guid}")]
        public async Task<ActionResult> Approve(Guid requestId)
        {
            var adminOid = User.GetOid();
            if (string.IsNullOrEmpty(adminOid))
            {
                return Unauthorized();
            }

            try
            {
                var redeemUrl = await _accessRequestService.ApproveAsync(requestId, adminOid);
                return Ok(new { redeemUrl });
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
        }

        [HttpPut]
        [Route("{requestId:guid}")]
        public async Task<ActionResult> Decline(Guid requestId)
        {
            var adminOid = User.GetOid();
            if (string.IsNullOrEmpty(adminOid))
            {
                return Unauthorized();
            }

            try
            {
                await _accessRequestService.DeclineAsync(requestId, adminOid);
                return Ok();
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
        }

        [HttpDelete]
        [Route("{requestId:guid}")]
        public async Task<ActionResult> Delete(Guid requestId)
        {
            try
            {
                await _accessRequestService.DeleteAsync(requestId);
                return NoContent();
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpPost]
        [Route("{requestId:guid}")]
        public async Task<ActionResult> ResendInvitation(Guid requestId)
        {
            try
            {
                var redeemUrl = await _accessRequestService.ResendInvitationAsync(requestId);
                if (redeemUrl == null)
                {
                    return BadRequest(new { message = "No invitation link available for this request." });
                }

                return Ok(new { redeemUrl });
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
        }

        /// <summary>The role to give a user.</summary>
        /// <param name="role">The new role; kebab-case on the wire, e.g. <c>diary-admin</c>.</param>
        public record SetRoleBody([System.ComponentModel.DataAnnotations.Required] AppRole? role);

        /// <summary>The outcome of removing a user.</summary>
        /// <param name="entraAccount">What became of their Entra account; kebab-case on the wire, e.g. <c>not-guest</c>.</param>
        public record RemoveUserResult(GuestRemoval entraAccount);
    }
}
