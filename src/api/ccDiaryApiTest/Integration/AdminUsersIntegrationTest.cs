// <copyright file="AdminUsersIntegrationTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.Integration
{
    using System.Net;
    using System.Net.Http.Json;
    using ccDiaryApi.Data.Model;
    using ccDiaryApi.Services;
    using Microsoft.Extensions.DependencyInjection;

    /// <summary>
    /// The admin page's Users tab: listing users, changing a role and removing someone, which
    /// must also stop their next sign-in from admitting them again.
    /// </summary>
    [TestClass]
    public class AdminUsersIntegrationTest
    {
        private const string AdminOid = "users-admin-oid";

        [TestInitialize]
        public async Task TestInit()
        {
            await SharedTestFactory.Factory.ClearDatabaseAsync();
            await SharedTestFactory.Factory.CreateAppUserAsync(AdminOid, AppRole.DiaryAdmin);
        }

        [TestCleanup]
        public void TestCleanup()
        {
            SharedTestFactory.Factory.GuestRemoval = GuestRemoval.Removed;
        }

        [TestMethod]
        public async Task Users_ListsEveryone_ForAnAdmin()
        {
            await SharedTestFactory.Factory.CreateAppUserAsync("users-contributor", AppRole.DiaryContributor);

            var users = await GetUsersAsync();

            CollectionAssert.AreEquivalent(
                new[] { AdminOid, "users-contributor" },
                users.Select(u => u.EntraObjectId).ToArray());
        }

        [TestMethod]
        [DataRow(null, HttpStatusCode.Unauthorized, DisplayName = "anonymous")]
        [DataRow("users-contributor", HttpStatusCode.Forbidden, DisplayName = "a contributor")]
        public async Task UserEndpoints_AreForAdminsOnly(string? oid, HttpStatusCode expected)
        {
            await SharedTestFactory.Factory.CreateAppUserAsync("users-contributor", AppRole.DiaryContributor);
            var target = await UserIdAsync("users-contributor");
            var client = oid == null ? Anonymous() : As(oid);

            Assert.AreEqual(expected, (await client.GetAsync("/api/v1/Admin/Users")).StatusCode);
            Assert.AreEqual(expected, (await client.PutAsJsonAsync($"/api/v1/Admin/SetRole/{target}", new { role = "diary-admin" })).StatusCode);
            Assert.AreEqual(expected, (await client.DeleteAsync($"/api/v1/Admin/RemoveUser/{target}")).StatusCode);
        }

        [TestMethod]
        public async Task SetRole_ChangesAnotherUsersRole()
        {
            await SharedTestFactory.Factory.CreateAppUserAsync("users-promote", AppRole.DiaryContributor);
            var target = await UserIdAsync("users-promote");

            var response = await As(AdminOid).PutAsJsonAsync($"/api/v1/Admin/SetRole/{target}", new { role = "diary-admin" });

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual(AppRole.DiaryAdmin, await RoleAsync("users-promote"));
        }

        [TestMethod]
        public async Task SetRole_OnYourOwnAccount_IsRefused()
        {
            var self = await UserIdAsync(AdminOid);

            var response = await As(AdminOid).PutAsJsonAsync($"/api/v1/Admin/SetRole/{self}", new { role = "diary-contributor" });

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            StringAssert.Contains(await response.Content.ReadAsStringAsync(), "You cannot change your own role.");
            Assert.AreEqual(AppRole.DiaryAdmin, await RoleAsync(AdminOid));
        }

        [TestMethod]
        public async Task SetRole_ForSomeoneUnknown_IsNotFound()
        {
            var response = await As(AdminOid).PutAsJsonAsync($"/api/v1/Admin/SetRole/{Guid.NewGuid()}", new { role = "diary-admin" });

            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        }

        [TestMethod]
        [DataRow("{}", DisplayName = "no role")]
        [DataRow("{\"role\":\"owner\"}", DisplayName = "an unknown role")]
        public async Task SetRole_WithoutAValidRole_IsABadRequest(string body)
        {
            await SharedTestFactory.Factory.CreateAppUserAsync("users-bad-role", AppRole.DiaryContributor);
            var target = await UserIdAsync("users-bad-role");

            var response = await As(AdminOid).PutAsync(
                $"/api/v1/Admin/SetRole/{target}",
                new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [TestMethod]
        public async Task RemoveUser_RemovesThem_AndTheirNextSignInIsNotAdmittedAgain()
        {
            const string oid = "users-remove";
            const string email = "remove-me@test.example";
            await AdmitThroughARequestAsync(oid, email);
            var target = await UserIdAsync(oid);

            var response = await As(AdminOid).DeleteAsync($"/api/v1/Admin/RemoveUser/{target}");

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            StringAssert.Contains(await response.Content.ReadAsStringAsync(), "\"entraAccount\":\"removed\"");
            Assert.IsNull(await UserAsync(oid));
            using var scope = SharedTestFactory.Factory.Services.CreateScope();
            var requests = await scope.ServiceProvider.GetRequiredService<IAccessRequestService>().GetAllAsync();
            Assert.AreEqual(RequestStatus.Declined, requests.Single(r => r.Email == email).Status);
            Assert.IsNull(
                await scope.ServiceProvider.GetRequiredService<IUserService>().GetOrCreateUserAsync(oid, email, "Removed"),
                "a removed user's approval must not admit them again");
        }

        [TestMethod]
        [DataRow(GuestRemoval.NotGuest, "not-guest", DisplayName = "a member account, which is kept")]
        [DataRow(GuestRemoval.Failed, "failed", DisplayName = "Graph failed")]
        [DataRow(GuestRemoval.NotConfigured, "not-configured", DisplayName = "Graph not configured")]
        public async Task RemoveUser_WhenTheEntraAccountStays_StillRemovesThem_AndKeepsTheAddressTiedToIt(GuestRemoval outcome, string reported)
        {
            const string oid = "users-return";
            const string email = "return@test.example";
            await AdmitThroughARequestAsync(oid, email);
            SharedTestFactory.Factory.GuestRemoval = outcome;

            var response = await As(AdminOid).DeleteAsync($"/api/v1/Admin/RemoveUser/{await UserIdAsync(oid)}");

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            StringAssert.Contains(await response.Content.ReadAsStringAsync(), $"\"entraAccount\":\"{reported}\"");
            Assert.IsNull(await UserAsync(oid));

            // Approved again, the same account gets back in; another account with the address does not.
            await AdmitThroughARequestAsync(oid, email);
            Assert.AreEqual(AppRole.DiaryContributor, await RoleAsync(oid));
            using var scope = SharedTestFactory.Factory.Services.CreateScope();
            Assert.IsNull(await scope.ServiceProvider.GetRequiredService<IUserService>().GetOrCreateUserAsync("users-impostor", email, "Impostor"));
        }

        [TestMethod]
        [DataRow(GuestRemoval.Removed, DisplayName = "deleted")]
        [DataRow(GuestRemoval.NotFound, DisplayName = "already gone")]
        public async Task RemoveUser_WhenTheGuestAccountIsGone_ApprovedAgain_AdmitsTheirNewAccount(GuestRemoval outcome)
        {
            const string email = "returning-guest@test.example";
            await AdmitThroughARequestAsync("users-old-guest", email);
            SharedTestFactory.Factory.GuestRemoval = outcome;

            await As(AdminOid).DeleteAsync($"/api/v1/Admin/RemoveUser/{await UserIdAsync("users-old-guest")}");

            // A fresh invitation makes a new guest account, which signs in with a new oid.
            await AdmitThroughARequestAsync("users-new-guest", email);
            Assert.AreEqual(AppRole.DiaryContributor, await RoleAsync("users-new-guest"));
        }

        [TestMethod]
        public async Task RemoveUser_OnYourOwnAccount_IsRefused()
        {
            var response = await As(AdminOid).DeleteAsync($"/api/v1/Admin/RemoveUser/{await UserIdAsync(AdminOid)}");

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.IsNotNull(await UserAsync(AdminOid));
        }

        [TestMethod]
        public async Task RemoveUser_ForSomeoneUnknown_IsNotFound()
        {
            var response = await As(AdminOid).DeleteAsync($"/api/v1/Admin/RemoveUser/{Guid.NewGuid()}");

            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        }

        [TestMethod]
        public async Task ReleaseEmail_ForAnAccountThatDoesNotHoldIt_LeavesItWithTheHolder()
        {
            const string email = "held@test.example";
            await AdmitThroughARequestAsync("users-holder", email);
            using var scope = SharedTestFactory.Factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<IUserService>();
            await users.RemoveAsync(await UserIdAsync("users-holder"), AdminOid);

            await users.ReleaseEmailAsync(email, "users-someone-else");
            await users.ReleaseEmailAsync("never-claimed@test.example", "users-holder");

            await AdmitThroughARequestAsync("users-holder", email);
            Assert.IsNull(await users.GetOrCreateUserAsync("users-someone-else", email, "Someone else"));
        }

        private static HttpClient As(string oid)
        {
            var client = SharedTestFactory.Factory.CreateClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.UserId, oid);
            return client;
        }

        private static HttpClient Anonymous()
        {
            var client = SharedTestFactory.Factory.CreateClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.NoAuth, "true");
            return client;
        }

        private static async Task<List<AppUserDto>> GetUsersAsync()
        {
            var response = await As(AdminOid).GetAsync("/api/v1/Admin/Users");
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<List<AppUserDto>>(SharedTestFactory.ApiJsonOptions) ?? new List<AppUserDto>();
        }

        private static async Task<AppUserDto?> UserAsync(string oid)
        {
            using var scope = SharedTestFactory.Factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IUserService>().GetUserByOidAsync(oid);
        }

        private static async Task<AppRole?> RoleAsync(string oid) => (await UserAsync(oid))?.Role;

        private static async Task<Guid> UserIdAsync(string oid) => (await UserAsync(oid))?.UserId ?? Guid.Empty;

        /// <summary>Requests access, has the admin approve it and signs in, as a new user does.</summary>
        private static async Task AdmitThroughARequestAsync(string oid, string email)
        {
            using var scope = SharedTestFactory.Factory.Services.CreateScope();
            var requests = scope.ServiceProvider.GetRequiredService<IAccessRequestService>();
            await requests.SubmitAsync("Someone", email);
            var pending = (await requests.GetPendingAsync()).Single(r => r.Email == email);
            await requests.ApproveAsync(pending.AccessRequestId, AdminOid);
            Assert.IsNotNull(await scope.ServiceProvider.GetRequiredService<IUserService>().GetOrCreateUserAsync(oid, email, "Someone"));
        }
    }
}
