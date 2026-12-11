// <copyright file="GuestRemoval.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    /// <summary>What became of a removed user's Entra account. Serialised kebab-case, e.g. "not-guest".</summary>
    public enum GuestRemoval
    {
        /// <summary>The guest account was deleted (it sits in Entra's recycle bin for 30 days).</summary>
        Removed,

        /// <summary>The directory has no such account, so there was nothing to delete.</summary>
        NotFound,

        /// <summary>The account is a member of the directory, not a guest, so it was left alone.</summary>
        NotGuest,

        /// <summary>Graph is not configured (a local run without credentials).</summary>
        NotConfigured,

        /// <summary>Graph refused or could not be reached; the account is still there.</summary>
        Failed,
    }
}
