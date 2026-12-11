// <copyright file="AccessRequestDto.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Data.Model
{
    using System.ComponentModel.DataAnnotations;
    using System.ComponentModel.DataAnnotations.Schema;

    [Table("AccessRequest")]
    public class AccessRequestDto
    {
        [Key]
        public Guid AccessRequestId { get; set; }

        [Required]
        [MaxLength(100)]
        required public string DisplayName { get; set; }

        [Required]
        [MaxLength(200)]
        required public string Email { get; set; }

        public RequestStatus Status { get; set; }

        public DateTime RequestedAt { get; set; }

        public DateTime? ProcessedAt { get; set; }

        public Guid? ProcessedByUserId { get; set; }

        [ForeignKey(nameof(ProcessedByUserId))]
        public AppUserDto? ProcessedBy { get; set; }

        [MaxLength(2048)]
        public string? InviteRedeemUrl { get; set; }

        /// <summary>
        /// Gets or sets the site the request was made from, where the invitation lands once accepted.
        /// Only one of the environment's own sites is ever kept (see <c>InviteRedirect</c>); null on
        /// requests made before it was recorded, which land on the configured site.
        /// </summary>
        [MaxLength(2048)]
        public string? RequestedFrom { get; set; }
    }
}
