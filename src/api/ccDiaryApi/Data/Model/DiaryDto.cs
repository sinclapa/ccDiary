// <copyright file="DiaryDto.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Data.Model
{
    using System.ComponentModel.DataAnnotations;
    using System.ComponentModel.DataAnnotations.Schema;

    [Table("Diary")]
    public class DiaryDto
    {
        [Key]
        public Guid? DiaryId { get; set; }

        [Required]
        [MaxLength(50, ErrorMessage = "Length must not exceed 50 characters")]
        [MinLength(5, ErrorMessage = "Length must be at least 5 characters")]
        required public string Title { get; set; }

        [Required]
        [MaxLength(50, ErrorMessage = "Length must not exceed 50 characters")]
        required public string Author { get; set; }

        public string? Description { get; set; }

        public string? OwnerId { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the diary is hidden from public view.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A hidden diary, and every entry in it, can be read only by an admin or the contributor
        /// who owns it; anyone else gets 404, as if it did not exist. See <c>IDiaryVisibility</c>.
        /// </para>
        /// <para>
        /// Nullable so that leaving it out of a request is not the same as sending false. A create
        /// without it makes a visible diary; an update or an archive import without it keeps the
        /// stored value, so a client that does not send the flag cannot unhide a diary by accident.
        /// Every diary the API returns has it set: a row written before it existed reads back as
        /// false, so nothing becomes hidden on its own.
        /// </para>
        /// </remarks>
        public bool? IsHidden { get; set; }
    }
}
