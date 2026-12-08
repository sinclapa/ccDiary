// <copyright file="AccessRequestIntegrationTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.Integration
{
    using System.Net;
    using System.Net.Http.Json;

    /// <summary>
    /// Anyone can submit an access request, so its body is bounded and checked before it is
    /// stored and, once approved, written into an invitation.
    /// </summary>
    [TestClass]
    public class AccessRequestIntegrationTest
    {
        [TestInitialize]
        public async Task TestInit()
        {
            await SharedTestFactory.Factory.ClearDatabaseAsync();
        }

        [TestMethod]
        public async Task Submit_WithAValidRequest_ReturnsCreated()
        {
            var response = await Submit("Valid Name", "valid@test.example");

            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        }

        [TestMethod]
        [DataRow(101, "valid@test.example", DisplayName = "name too long")]
        [DataRow(0, "valid@test.example", DisplayName = "name missing")]
        [DataRow(10, "not-an-address", DisplayName = "malformed address")]
        [DataRow(10, "", DisplayName = "address missing")]
        public async Task Submit_WithAnInvalidRequest_ReturnsBadRequest(int nameLength, string email)
        {
            var response = await Submit(new string('n', nameLength), email);

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [TestMethod]
        public async Task Submit_WithAnOverlongAddress_ReturnsBadRequest()
        {
            var response = await Submit("Valid Name", new string('a', 250) + "@test.example");

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        }

        private static async Task<HttpResponseMessage> Submit(string displayName, string email)
        {
            var client = SharedTestFactory.Factory.CreateDefaultClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.NoAuth, "true");
            return await client.PostAsJsonAsync("/api/v1/AccessRequest/Submit", new { displayName, email });
        }
    }
}
