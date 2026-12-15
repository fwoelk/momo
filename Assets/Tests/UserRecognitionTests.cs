using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public class UserRecognitionTests
{
    FakeVoiceAnalysisServer voiceAnalysisServer;
    UserRecognition users;

    static readonly float[] Print = { 0.6f, 0.8f };

    [SetUp]
    public void SetUp()
    {
        voiceAnalysisServer = new FakeVoiceAnalysisServer();
        users = new UserRecognition(voiceAnalysisServer.ZoneOf, voiceAnalysisServer, listRetrySeconds: 0.1f);
    }

    [TearDown]
    public void TearDown() => users.Dispose();

    static UserRecognition.Match[] Matches(params (string user, float score)[] matches) =>
        matches.Select(m => new UserRecognition.Match { user = m.user, score = m.score }).ToArray();

    void Hear(float seconds, params (string user, float score)[] matches) =>
        users.Hear(Matches(matches), Print, seconds);

    // What was stored on the voice analysis server since the last call: the user and how many voiceprints.
    (string user, int voiceprints)[] Stored()
    {
        var stored = voiceAnalysisServer.Stored.ToArray();
        voiceAnalysisServer.Stored.Clear();
        return stored;
    }

    [Test]
    public void AtTheStart_TheVoiceIsUnknown()
    {
        Assert.That(users.User, Is.Null);
        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
        Assert.That(users.Speaker, Is.EqualTo("unknown voice"));
    }

    [TestCase(0.44f)]
    [TestCase(0.9f)]
    public void Sure_IsThatUserAndTheVoiceprintIsAddedToTheirs(float score)
    {
        Hear(3, ("Anna", score), ("Bob", 0.1f));

        Assert.That(users.User, Is.EqualTo("Anna"));
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 1) }));
    }

    [Test]
    public void Sure_OfAnotherUser_SwitchesToThem()
    {
        Hear(3, ("Anna", 0.7f));

        Hear(3, ("Bob", 0.5f), ("Anna", 0.2f));

        Assert.That(users.SpeakerCue, Is.EqualTo("Bob"));
    }

    [TestCase(0.4399f)]
    [TestCase(0.33f)]
    public void Unsure_KeepsTheUserAndAsks(float score)
    {
        Hear(3, ("Anna", 0.7f));
        Stored();

        Hear(3, ("Bob", score), ("Anna", 0.3f));

        Assert.That(users.User, Is.EqualTo("Anna"));
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna?"));
        Assert.That(users.Speaker, Is.EqualTo("Anna"));
        Assert.That(Stored(), Is.Empty);
    }

    [Test]
    public void Unsure_WithoutAUser_AsksAboutTheBestMatch()
    {
        Hear(3, ("Bob", 0.4f));

        Assert.That(users.User, Is.Null);
        Assert.That(users.SpeakerCue, Is.EqualTo("Bob?"));
        Assert.That(users.CollectedVoiceprints, Is.EqualTo(1), "the voice is still unknown");
    }

    [TestCase(0.3299f)]
    [TestCase(-0.2f)]
    public void Unknown_TheUserBecomesUnknown(float score)
    {
        Hear(3, ("Anna", 0.7f));
        Stored();

        Hear(3, ("Anna", score));

        Assert.That(users.User, Is.Null);
        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
        Assert.That(Stored(), Is.Empty);
    }

    [Test]
    public void Unknown_WithoutStoredUsers()
    {
        Hear(3);

        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
    }

    [Test]
    public void ShortUtterance_KeepsTheUser()
    {
        Hear(3, ("Anna", 0.7f));
        Stored();

        Hear(1.99f, ("Bob", 0.9f));
        Assert.That(Stored(), Is.Empty);
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
        Hear(1.99f, ("Anna", 0.1f));
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
        Hear(2, ("Bob", 0.9f));
        Assert.That(users.SpeakerCue, Is.EqualTo("Bob"), "2 s is long enough");
    }

    [Test]
    public void ShortUtterance_KeepsTheQuestion()
    {
        Hear(3, ("Anna", 0.7f));
        Hear(3, ("Anna", 0.4f));

        Hear(1, ("Anna", 0.9f));

        Assert.That(users.SpeakerCue, Is.EqualTo("Anna?"));
    }

    [Test]
    public void UnknownVoice_CollectsTheVoiceprintsOfItsUtterancesOfAtLeast1Second()
    {
        Hear(3, ("Anna", 0.1f));
        Hear(1, ("Anna", 0.9f));
        Hear(0.99f, ("Anna", 0.1f));

        Assert.That(users.CollectedVoiceprints, Is.EqualTo(2));
        Assert.That(users.CollectedSeconds, Is.EqualTo(4f));
    }

    [Test]
    public void KnownUser_CollectsNothing()
    {
        Hear(3, ("Anna", 0.7f));
        Hear(1, ("Anna", 0.1f));

        Assert.That(users.CollectedVoiceprints, Is.Zero);
    }

    [Test]
    public void Introduce_ConsentYesForANewName_StoresTheCollectedVoiceprintsAtOnce()
    {
        Hear(4, ("Bob", 0.1f));
        Hear(1.5f, ("Bob", 0.1f));

        users.Introduce("Anna", true);

        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 2) }));
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
        Assert.That(users.CollectedVoiceprints, Is.Zero);
    }

    [Test]
    public void Introduce_ConsentYesForANewName_WithoutVoiceprints_StoresTheirFirst()
    {
        users.Introduce("Anna", true);

        Assert.That(Stored(), Is.Empty);
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
        Hear(0.5f, ("Bob", 0.1f));
        Assert.That(Stored(), Is.Empty, "too short to collect");
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"), "Anna has no voiceprint yet, so her voice is unknown but hers");

        Hear(3, ("Bob", 0.1f));

        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 1) }));
    }

    [Test]
    public void NewUser_BeforeStoring_AnotherUserSurelySpeaking_TakesOver()
    {
        users.Introduce("Anna", true);

        Hear(3, ("Bob", 0.6f));

        Assert.That(Stored(), Is.EqualTo(new[] { ("Bob", 1) }));
        Assert.That(users.SpeakerCue, Is.EqualTo("Bob"));
    }

    [Test]
    public async Task StoringFails_ForANewUser_StoresTheVoiceprintsAgainWithTheNextUtterance()
    {
        voiceAnalysisServer.StoreFails = true;
        Hear(4, ("Bob", 0.1f));
        users.Introduce("Anna", true);
        await TestUtil.WaitUntil(() => users.StoreStatus != null);
        Stored();

        Assert.That(users.CollectedVoiceprints, Is.EqualTo(1));
        voiceAnalysisServer.StoreFails = false;
        Hear(3, ("Bob", 0.1f));
        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 2) }));
    }

    [Test]
    public async Task StoringFails_AfterTheUserChanged_DropsThem()
    {
        voiceAnalysisServer.StoreFails = true;
        voiceAnalysisServer.HoldsStores = true;
        Hear(4, ("Bob", 0.1f));
        users.Introduce("Anna", true);
        Hear(3, ("Bob", 0.6f));

        voiceAnalysisServer.ReleaseStores();
        await TestUtil.WaitUntil(() => users.StoreStatus != null);

        Assert.That(users.CollectedVoiceprints, Is.Zero);
    }

    [Test]
    public async Task StoringFails_ForAKnownUser_DropsThem()
    {
        voiceAnalysisServer.StoreFails = true;
        Hear(3, ("Anna", 0.7f));
        await TestUtil.WaitUntil(() => users.StoreStatus != null);
        Stored();

        Assert.That(users.CollectedVoiceprints, Is.Zero);
        voiceAnalysisServer.StoreFails = false;
        Hear(3, ("Anna", 0.7f));
        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 1) }));
    }

    [Test]
    public void Introduce_ConsentYesForAKnownName_AddsTheirSureVoiceprintsToTheirs()
    {
        Hear(3, ("Anna", 0.36f), ("Bob", 0.1f));
        Hear(1, ("Anna", 0.5f), ("Bob", 0.1f));

        users.Introduce("anna", true);

        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"), "spelled as stored");
        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 1) }), "the unsure one is rejected");
    }

    [Test]
    public void Introduce_ConfirmingTheUnsureUser_KeepsThemButStoresNoUnsureVoiceprint()
    {
        Hear(3, ("Anna", 0.7f));
        Hear(3, ("Anna", 0.4f));
        Hear(1, ("Anna", 0.2f));
        Stored();

        users.Introduce("Anna", true);

        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
        Assert.That(Stored(), Is.Empty);
        Assert.That(users.StoreStatus, Is.EqualTo(UserRecognition.StoredNone("Anna", 2, UserRecognition.RejectedWhy("Anna", false))));
    }

    [Test]
    public void Introduce_TheUnsureUserIsSomeoneElse_StoresNoVoiceprintCloserToAnother()
    {
        Hear(3, ("Anna", 0.7f), ("Bob", 0.2f));
        Hear(3, ("Anna", 0.4f), ("Bob", 0.3f));
        Stored();

        users.Introduce("Bob", true);

        Assert.That(users.SpeakerCue, Is.EqualTo("Bob"));
        Assert.That(Stored(), Is.Empty);
    }

    // The storing check (#206): another voice taken for the user is not added to their voiceprint.

    [Test]
    public void Introduce_TheUser_UnsureVoiceprintsOfAnotherVoice_AreRejected()
    {
        Hear(3, ("Felix", 0.7f), ("Larissa", 0.2f));
        Stored();
        Hear(3, ("Felix", 0.38f), ("Larissa", 0.3f));
        Hear(4, ("Felix", 0.36f), ("Larissa", 0.25f));
        Hear(12, ("Felix", 0.39f), ("Larissa", 0.29f));
        Assert.That(users.SpeakerCue, Is.EqualTo("Felix?"));

        users.Introduce("Felix", true);

        Assert.That(Stored(), Is.Empty);
        Assert.That(users.StoreStatus, Is.EqualTo(UserRecognition.StoredNone("Felix", 3, UserRecognition.RejectedWhy("Felix", false))));
    }

    [Test]
    public async Task Introduce_AKnownName_StoresOnlyVoiceprintsSureForThemAndCloserToNoOther()
    {
        Hear(3, ("Felix", 0.7f));
        Hear(3, ("Felix", 0.4f));                    // unsure: rejected
        Hear(1.5f, ("Felix", 0.8f));                 // sure: stored
        Hear(1.5f, ("Bob", 0.6f), ("Felix", 0.5f));  // closer to Bob: rejected
        Stored();
        var events = new List<(string user, int stored, int rejected)>();
        users.Stored += (user, stored, rejected) => events.Add((user, stored.Count, rejected.Count));

        users.Introduce("Felix", true);

        Assert.That(Stored(), Is.EqualTo(new[] { ("Felix", 1) }));
        await TestUtil.WaitUntil(() => events.Count == 1);
        Assert.That(events, Is.EqualTo(new[] { ("Felix", 1, 2) }));
        await TestUtil.WaitUntil(() => users.StoreStatus != null);
        Assert.That(users.StoreStatus, Is.EqualTo(UserRecognition.StoredSome("Felix", 1, 3, 1, 2, UserRecognition.RejectedWhy("Felix", false))));
    }

    [Test]
    public async Task Introduce_ANewName_RejectsVoiceprintsSureForAnotherUser_AndSaysWhy()
    {
        Hear(3, ("Bob", 0.2f));
        Hear(1.5f, ("Bob", 0.5f));

        users.Introduce("Anna", true);

        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 1) }));
        await TestUtil.WaitUntil(() => users.StoreStatus != null);
        Assert.That(users.StoreStatus, Does.EndWith("1 rejected: " + UserRecognition.RejectedWhy("Anna", true)));
    }

    [Test]
    public void Introduce_ANewName_AllRejected_StoresTheirNextVoiceprint()
    {
        Hear(1.5f, ("Bob", 0.5f));

        users.Introduce("Anna", true);

        Assert.That(Stored(), Is.Empty);
        Hear(3, ("Bob", 0.1f));
        Assert.That(Stored(), Is.EqualTo(new[] { ("Anna", 1) }));
    }

    [Test]
    public async Task Sure_RaisesStoredWithTheVoiceprintAndNoneRejected()
    {
        var events = new List<(string user, int stored, int rejected)>();
        users.Stored += (user, stored, rejected) => events.Add((user, stored.Count, rejected.Count));

        Hear(3, ("Anna", 0.7f));

        await TestUtil.WaitUntil(() => events.Count == 1);
        Assert.That(events, Is.EqualTo(new[] { ("Anna", 1, 0) }));
    }

    [Test]
    public void Introduce_ConsentNo_MakesAGuestAndStoresNothing()
    {
        Hear(12, ("Anna", 0.1f));

        users.Introduce("Max", false);

        Assert.That(Stored(), Is.Empty);
        Assert.That(users.User, Is.Null);
        Assert.That(users.SpeakerCue, Is.EqualTo("guest"));
        Assert.That(users.Speaker, Is.EqualTo("guest"));
        Assert.That(users.CollectedVoiceprints, Is.Zero);
    }

    [Test]
    public void Guest_StaysAGuestWhileTheVoiceIsUnknown()
    {
        users.Introduce("Max", false);

        Hear(3, ("Anna", 0.1f));

        Assert.That(users.SpeakerCue, Is.EqualTo("guest"));
        Assert.That(users.CollectedVoiceprints, Is.Zero);
        Hear(3, ("Anna", 0.6f));
        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"), "a sure match ends it");
    }

    [Test]
    public void AfterLongSilence_AGuestBecomesAnUnknownVoice()
    {
        users.Introduce("Max", false);

        users.AfterLongSilence();

        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
        Hear(3, ("Anna", 0.1f));
        Assert.That(users.CollectedVoiceprints, Is.EqualTo(1));
    }

    [Test]
    public void AfterLongSilence_AUserStays()
    {
        Hear(3, ("Anna", 0.7f));

        users.AfterLongSilence();

        Assert.That(users.SpeakerCue, Is.EqualTo("Anna"));
    }

    [Test]
    public void Choose_SetsTheUserByHand()
    {
        Hear(3, ("Anna", 0.1f));

        users.Choose("Bob");

        Assert.That(users.SpeakerCue, Is.EqualTo("Bob"));
        Assert.That(users.CollectedVoiceprints, Is.Zero);
        users.Choose(null);
        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
    }

    // The stored users

    [Test]
    public async Task Start_ListsTheStoredUsers_WhoAreKnownThen()
    {
        voiceAnalysisServer.Users = FakeVoiceAnalysisServer.StoredUsers(("Anna", 3), ("Jane", 1));

        users.Start();
        await TestUtil.WaitUntil(() => users.StoredUsers != null);
        Hear(3, ("Jane", 0.5f));

        Assert.That(users.StoredUsers.Select(u => (u.user, u.count)), Is.EqualTo(new[] { ("Anna", 3), ("Jane", 1) }));
        Assert.That(users.StoredUsersError, Is.Null);
        Assert.That(users.KnownUsers, Is.EqualTo(new[] { "Anna", "Jane" }));
    }

    [Test]
    public async Task Start_ListingFails_SaysSoAndAsksAgainUntilItWorks()
    {
        voiceAnalysisServer.ListFails = true;

        users.Start();
        await TestUtil.WaitUntil(() => users.StoredUsersError != null);

        Assert.That(users.StoredUsers, Is.Null);
        Assert.That(users.StoredUsersError, Is.EqualTo("Couldn't list stored users, voice analysis server down?"));
        await TestUtil.WaitUntil(() => voiceAnalysisServer.ListRequests == 2);
        voiceAnalysisServer.ListFails = false;
        voiceAnalysisServer.Users = FakeVoiceAnalysisServer.StoredUsers(("Anna", 2));
        await TestUtil.WaitUntil(() => users.StoredUsers != null);
        Assert.That(users.StoredUsersError, Is.Null);
        Assert.That(users.KnownUsers, Is.EqualTo(new[] { "Anna" }));
    }

    [Test]
    public async Task Dispose_StopsAskingAgain()
    {
        voiceAnalysisServer.ListFails = true;
        users.Start();

        users.Dispose();
        await Awaitable.WaitForSecondsAsync(0.3f);

        Assert.That(voiceAnalysisServer.ListRequests, Is.EqualTo(1));
    }

    [Test]
    public async Task Storing_SaysHowManyAreStoredAndListsTheUsersAgain()
    {
        voiceAnalysisServer.Users = FakeVoiceAnalysisServer.StoredUsers(("Anna", 3));
        users.Start();
        await TestUtil.WaitUntil(() => users.StoredUsers != null);

        Hear(3, ("Anna", 0.7f));
        await TestUtil.WaitUntil(() => users.StoreStatus != null);

        Assert.That(users.StoreStatus, Is.EqualTo(UserRecognition.StoredAll("Anna", 1, 4)));
        await TestUtil.WaitUntil(() => voiceAnalysisServer.ListRequests == 2);
    }

    [Test]
    public async Task StoringFails_SaysWhy()
    {
        voiceAnalysisServer.StoreFails = true;

        Hear(3, ("Anna", 0.7f));
        await TestUtil.WaitUntil(() => users.StoreStatus != null);

        Assert.That(users.StoreStatus, Is.EqualTo("Storing the voiceprints failed (502)"));
    }

    [Test]
    public void WithoutAVoiceAnalysisServer_NothingIsStored()
    {
        users = new UserRecognition(voiceAnalysisServer.ZoneOf);

        Hear(3, ("Anna", 0.7f));
        users.Start();

        Assert.That(users.User, Is.EqualTo("Anna"));
        Assert.That(users.StoreStatus, Is.Null);
        Assert.That(users.StoredUsers, Is.Null);
    }

    // Deleting a user

    [Test]
    public async Task Delete_TheUser_MakesTheVoiceUnknownAtOnceAndListsTheUsersAgain()
    {
        Hear(3, ("Jane", 0.5f));
        voiceAnalysisServer.Users = FakeVoiceAnalysisServer.StoredUsers(("Anna", 2));

        await users.DeleteAsync("jane");

        Assert.That(voiceAnalysisServer.Deleted, Is.EqualTo(new[] { "jane" }));
        Assert.That(users.User, Is.Null);
        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
        Assert.That(users.StoreStatus, Is.EqualTo("Deleted jane's voiceprint and user memory."));
        await TestUtil.WaitUntil(() => users.KnownUsers.Contains("Anna"));
        Assert.That(users.KnownUsers, Is.EqualTo(new[] { "Anna" }));
    }

    [Test]
    public async Task Delete_TheUser_RaisesUserDeletedWithTheStoredName_ButNotWhenItFails()
    {
        var deleted = new List<string>();
        users.UserDeleted += deleted.Add;

        await users.DeleteAsync("jane");

        Assert.That(deleted, Is.EqualTo(new[] { "jane" }));

        voiceAnalysisServer.DeleteFails = true;
        await users.DeleteAsync("anna");

        Assert.That(deleted, Is.EqualTo(new[] { "jane" }));
    }

    [Test]
    public async Task Delete_TheUserTheCueAsksAbout_NoLongerAsks()
    {
        Hear(3, ("Jane", 0.4f));
        Assert.That(users.SpeakerCue, Is.EqualTo("Jane?"));

        await users.DeleteAsync("Jane");

        Assert.That(users.SpeakerCue, Is.EqualTo("unknown voice"));
        Assert.That(users.CollectedVoiceprints, Is.EqualTo(1));
    }

    [Test]
    public async Task Delete_AnotherUser_KeepsTheUser()
    {
        Hear(3, ("Jane", 0.5f), ("Anna", 0.1f));

        await users.DeleteAsync("Anna");

        Assert.That(users.User, Is.EqualTo("Jane"));
        Assert.That(users.KnownUsers, Is.EqualTo(new[] { "Jane" }));
    }

    [Test]
    public async Task Delete_ThenIntroduce_IsANewUserAgain()
    {
        Hear(3, ("Jane", 0.5f));
        await users.DeleteAsync("Jane");
        Hear(3);
        Stored();

        users.Introduce("Jane", true);

        Assert.That(Stored(), Is.EqualTo(new[] { ("Jane", 1) }));
    }

    [Test]
    public async Task DeleteFails_KeepsTheUserAndSaysWhy()
    {
        Hear(3, ("Jane", 0.5f));
        voiceAnalysisServer.DeleteFails = true;

        await users.DeleteAsync("Jane");

        Assert.That(users.User, Is.EqualTo("Jane"));
        Assert.That(users.StoreStatus, Is.EqualTo("Deleting Jane failed (502): deleting the user memory failed"));
    }
}
