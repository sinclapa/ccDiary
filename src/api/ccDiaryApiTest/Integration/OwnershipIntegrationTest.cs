// <copyright file="OwnershipIntegrationTest.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApiTest.Integration
{
    using System.Net;
    using System.Net.Http.Json;
    using ccDiaryApi.Data.Model;

    /// <summary>
    /// A contributor can write only to diaries they own. Ids travel in request bodies, so these
    /// check that naming another owner's diary or entry there reaches nothing of theirs. They run
    /// the real pipeline, with roles coming from AppUser rows as in production.
    /// </summary>
    [TestClass]
    public class OwnershipIntegrationTest
    {
        private const string OwnerOid = "ownership-owner";
        private const string IntruderOid = "ownership-intruder";

        private static readonly DateTime EntryDate = new DateTime(1916, 7, 1, 7, 30, 0, DateTimeKind.Utc);

        private HttpClient _owner = null!;
        private HttpClient _intruder = null!;
        private DiaryDto _ownersDiary = null!;
        private DiaryDto _intrudersDiary = null!;
        private DiaryEntryDto _ownersEntry = null!;

        [TestInitialize]
        public async Task TestInit()
        {
            await SharedTestFactory.Factory.ClearDatabaseAsync();
            await SharedTestFactory.Factory.CreateAppUserAsync(OwnerOid, AppRole.DiaryContributor);
            await SharedTestFactory.Factory.CreateAppUserAsync(IntruderOid, AppRole.DiaryContributor);

            _owner = ClientFor(OwnerOid);
            _intruder = ClientFor(IntruderOid);

            _ownersDiary = await CreateDiary(_owner, new DiaryDto { Title = "Owner's diary", Author = "Owner" });
            _intrudersDiary = await CreateDiary(_intruder, new DiaryDto { Title = "Intruder's diary", Author = "Intruder" });
            _ownersEntry = await CreateEntry(_owner, new DiaryEntryDto
            {
                DiaryId = _ownersDiary.DiaryId!.Value,
                Date = EntryDate,
                Location = "Albert",
                Entry = "Original text",
            });
        }

        [TestMethod]
        public async Task CreatingADiaryWithAnExistingId_CreatesANewOne_AndLeavesTheOriginalAlone()
        {
            var created = await CreateDiary(_intruder, new DiaryDto
            {
                DiaryId = _ownersDiary.DiaryId,
                Title = "Taken over",
                Author = "Intruder",
            });

            Assert.AreNotEqual(_ownersDiary.DiaryId, created.DiaryId);
            var original = await GetDiary(_ownersDiary.DiaryId!.Value);
            Assert.AreEqual(OwnerOid, original.OwnerId);
            Assert.AreEqual("Owner's diary", original.Title);
        }

        [TestMethod]
        public async Task CreatingAnEntryWithAnExistingId_CreatesANewOne_AndLeavesTheOriginalAlone()
        {
            var created = await CreateEntry(_intruder, new DiaryEntryDto
            {
                DiaryEntryId = _ownersEntry.DiaryEntryId,
                DiaryId = _intrudersDiary.DiaryId!.Value,
                Date = EntryDate,
                Location = "Elsewhere",
                Entry = "Impostor text",
            });

            Assert.AreNotEqual(_ownersEntry.DiaryEntryId, created.DiaryEntryId);
            await AssertOwnersEntryIsUntouched();
        }

        [TestMethod]
        [DataRow(0, DisplayName = "same date")]
        [DataRow(1, DisplayName = "moved date")]
        public async Task UpdatingAnEntryThatLivesInAnotherDiary_IsRejected(int yearsMoved)
        {
            // The intruder owns the diary the body names, so the ownership check alone passes.
            var response = await _intruder.PutAsJsonAsync("/api/v1/DiaryEntry/Update", new DiaryEntryDto
            {
                DiaryEntryId = _ownersEntry.DiaryEntryId,
                DiaryId = _intrudersDiary.DiaryId!.Value,
                Date = EntryDate.AddYears(yearsMoved),
                Location = "Elsewhere",
                Entry = "Impostor text",
            });

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            await AssertOwnersEntryIsUntouched();
            var intrudersEntries = await _intruder.GetFromJsonAsync<List<DiaryEntryDto>>(
                $"/api/v1/DiaryEntry/GetDiaryEntries/{_intrudersDiary.DiaryId}", SharedTestFactory.ApiJsonOptions);
            Assert.AreEqual(0, intrudersEntries!.Count);
        }

        [TestMethod]
        public async Task UpdatingADiary_CannotRewriteItsOwner()
        {
            var response = await _owner.PutAsJsonAsync("/api/v1/Diary/Update", new DiaryDto
            {
                DiaryId = _ownersDiary.DiaryId,
                Title = "Renamed diary",
                Author = "Owner",
                OwnerId = IntruderOid,
            });

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            var stored = await GetDiary(_ownersDiary.DiaryId!.Value);
            Assert.AreEqual("Renamed diary", stored.Title);
            Assert.AreEqual(OwnerOid, stored.OwnerId);
        }

        private static HttpClient ClientFor(string oid)
        {
            var client = SharedTestFactory.Factory.CreateDefaultClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.UserId, oid);
            return client;
        }

        private static async Task<DiaryDto> CreateDiary(HttpClient client, DiaryDto diary)
        {
            var response = await client.PostAsJsonAsync("/api/v1/Diary/Create", diary);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
            var created = await response.Content.ReadFromJsonAsync<DiaryDto>(SharedTestFactory.ApiJsonOptions);
            Assert.IsNotNull(created);
            return created;
        }

        private static async Task<DiaryEntryDto> CreateEntry(HttpClient client, DiaryEntryDto entry)
        {
            var response = await client.PostAsJsonAsync("/api/v1/DiaryEntry/Create", entry);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
            var created = await response.Content.ReadFromJsonAsync<DiaryEntryDto>(SharedTestFactory.ApiJsonOptions);
            Assert.IsNotNull(created);
            return created;
        }

        private async Task<DiaryDto> GetDiary(Guid diaryId)
        {
            var diary = await _owner.GetFromJsonAsync<DiaryDto>($"/api/v1/Diary/Get/{diaryId}", SharedTestFactory.ApiJsonOptions);
            Assert.IsNotNull(diary);
            return diary;
        }

        private async Task AssertOwnersEntryIsUntouched()
        {
            var entry = await _owner.GetFromJsonAsync<DiaryEntryDto>(
                $"/api/v1/DiaryEntry/Get/{_ownersEntry.DiaryEntryId}", SharedTestFactory.ApiJsonOptions);
            Assert.IsNotNull(entry);
            Assert.AreEqual(_ownersDiary.DiaryId, entry.DiaryId);
            Assert.AreEqual("Original text", entry.Entry);
            Assert.AreEqual(EntryDate, entry.Date);

            var entries = await _owner.GetFromJsonAsync<List<DiaryEntryDto>>(
                $"/api/v1/DiaryEntry/GetDiaryEntries/{_ownersDiary.DiaryId}", SharedTestFactory.ApiJsonOptions);
            Assert.AreEqual(1, entries!.Count);
        }
    }
}
