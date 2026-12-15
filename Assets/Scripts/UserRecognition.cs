using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

/// <summary>
/// Decides from the voice analysis server's matches who the user is (ADR 0010, #22), and gives the speaker of the cue that tells
/// the agent who speaks (<see cref="Cue"/>, ADR 0014): <c>Anna</c>, <c>Anna?</c>, <c>unknown voice</c> or <c>guest</c>.
/// <list type="bullet">
/// <item>Utterances shorter than <see cref="MinSeconds"/> never change the user.</item>
/// <item>Sure: the best match is that user, also when it is another one; the voiceprint is added to theirs.</item>
/// <item>Unsure: the user stays, and the cue asks about them (<c>Anna?</c>), or about the best match if there is no user.</item>
/// <item>Unknown: the user becomes unknown, unless they are a guest, whose voice is never stored.</item>
/// </list>
/// While the voice is unknown or unsure, the voiceprints of its utterances of at least <see cref="MinCollectSeconds"/>
/// are collected. The agent settles who it is with its tool <c>report_user</c> (<see cref="OpenClawAgentSession"/>), which
/// <see cref="Introduce"/> acts on: with consent the collected voiceprints are stored for that user at once; a new
/// user without any waits for their first. A guest becomes an unknown voice again after a long silence
/// (<see cref="AfterLongSilence"/>).
/// It stores the voiceprints on the voice analysis server itself (<see cref="IVoiceAnalysis"/>, #52); if that fails, a new user's are
/// collected again and stored with their next utterance. It lists the stored users from <see cref="Start"/> on, again
/// <see cref="ListRetrySeconds"/> after a failure until it works, and after every storing and deletion, and deletes a
/// user (<see cref="DeleteAsync"/>). <see cref="StoredUsers"/>, <see cref="StoredUsersError"/> and
/// <see cref="StoreStatus"/> say how that went, for the Speaker tab.
/// </summary>
public class UserRecognition : IDisposable
{
    public const float MinSeconds = 2;
    public const float MinCollectSeconds = 1;   // shorter ones ("yes", a name) would count as much as a sentence in the mean
    public const string UnknownVoice = "unknown voice";
    public const string Guest = "guest";
    public const float ListRetrySeconds = 5;
    public const string StoredUsersUnavailable = "Couldn't list stored users, voice analysis server down?";

    /// <summary>How well an utterance matches the stored voiceprint of a user: their cosine similarity.</summary>
    [Serializable]
    public class Match
    {
        public string user;
        public float score;
    }

    /// <summary>A user with a stored voiceprint, and how many voiceprints it is the mean of.</summary>
    [Serializable]
    public class StoredUser
    {
        public string user;
        public int count;
    }

    /// <summary>Where a score lies against the two thresholds (<see cref="SpeakerThresholds"/>, the Speaker tab): below both, between them, or above both.</summary>
    public enum Zone { Below, Unsure, Sure }

    // The voiceprint of an utterance as it waits to be stored: how long the utterance was, and its matches when it was heard.
    readonly struct Heard
    {
        public readonly float[] Voiceprint;
        public readonly float Seconds;
        public readonly IReadOnlyList<Match> Matches;
        public Heard(float[] voiceprint, float seconds, IReadOnlyList<Match> matches) { Voiceprint = voiceprint; Seconds = seconds; Matches = matches; }
    }

    // Voiceprints to add to a user on the voice analysis server, created if needed, and those the storing check rejected.
    class Storing
    {
        public readonly string User;
        public readonly IReadOnlyList<Heard> Utterances;
        public readonly IReadOnlyList<float[]> Rejected;
        public readonly bool NewUser;   // not a stored user when checked: only a sure match of another user is rejected
        public Storing(string user, IReadOnlyList<Heard> utterances, IReadOnlyList<float[]> rejected, bool newUser)
        {
            User = user;
            Utterances = utterances;
            Rejected = rejected;
            NewUser = newUser;
        }
        public IReadOnlyList<float[]> Voiceprints => Utterances.Select(u => u.Voiceprint).ToList();
    }

    readonly Func<float, Zone> zoneOf;
    readonly IVoiceAnalysis voiceAnalysisServer;
    readonly float listRetrySeconds;
    readonly CancellationTokenSource stop = new CancellationTokenSource();
    bool listing;     // the stored users are being listed
    bool listAgain;   // and are to be listed again when that is over
    readonly List<Heard> collected = new List<Heard>();
    readonly SortedSet<string> knownUsers = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
    string unsureOf;      // the name the cue asks about; null if the last decision was not unsure
    bool collectingForUser;   // User is a new user whose voiceprints are stored as soon as there are any

    /// <param name="zoneOf">Where a score lies against the thresholds (<see cref="VoiceAnalysisServer.ZoneOf"/>).</param>
    /// <param name="voiceAnalysisServer">Where voiceprints are stored; null if there is none, then nothing is stored or listed.</param>
    /// <param name="listRetrySeconds">How long to wait before the stored users are asked for again after a failure.</param>
    public UserRecognition(Func<float, Zone> zoneOf, IVoiceAnalysis voiceAnalysisServer = null, float listRetrySeconds = ListRetrySeconds)
    {
        this.zoneOf = zoneOf;
        this.voiceAnalysisServer = voiceAnalysisServer;
        this.listRetrySeconds = listRetrySeconds;
    }

    /// <summary>Stops asking for the stored users again.</summary>
    public void Dispose()
    {
        if (!stop.IsCancellationRequested)
            stop.Cancel();
    }

    /// <summary>
    /// The unknown voices got a user (the name) or none (null): the user consented to storing their voice, or did not, or the
    /// collection was discarded by hand. For the utterance log (#236).
    /// </summary>
    public event Action<string> Settled;

    /// <summary>
    /// Voiceprints were stored for a user (the name, the voiceprints stored), and others the storing check rejected
    /// (#206). For the utterance log.
    /// </summary>
    public event Action<string, IReadOnlyList<float[]>, IReadOnlyList<float[]>> Stored;

    /// <summary>The name of the user; null while the voice is unknown or the user is a guest.</summary>
    public string User { get; private set; }
    public bool IsGuest { get; private set; }
    /// <summary>The users with a stored voiceprint, as far as known from the matches and <see cref="Know"/>.</summary>
    public IEnumerable<string> KnownUsers => knownUsers;
    public int CollectedVoiceprints => collected.Count;
    public float CollectedSeconds => collected.Sum(c => c.Seconds);
    /// <summary>The users with a stored voiceprint as the voice analysis server listed them last; null before that, or while listing them fails.</summary>
    public StoredUser[] StoredUsers { get; private set; }
    /// <summary><see cref="StoredUsersUnavailable"/> while listing the stored users fails; null otherwise.</summary>
    public string StoredUsersError { get; private set; }
    /// <summary>The result of the last storing of voiceprints or deletion of a user on the voice analysis server, or its error; null before the first.</summary>
    public string StoreStatus { get; private set; }

    /// <summary>The speaker in the cue of the next message: <c>Anna</c>, <c>Anna?</c>, <c>unknown voice</c> or <c>guest</c>.</summary>
    public string SpeakerCue => unsureOf != null ? unsureOf + "?"
        : IsGuest ? Guest
        : User ?? UnknownVoice;

    /// <summary>The name of whoever speaks as the chat shows it: the speaker of the cue without question mark.</summary>
    public string Speaker => SpeakerCue.TrimEnd('?');

    // Whether the voiceprints of utterances are collected: while it is not sure who speaks, or for a new user.
    bool Collecting => unsureOf != null || collectingForUser || (User == null && !IsGuest);

    /// <summary>
    /// Decides who spoke an utterance of <paramref name="seconds"/> from its <paramref name="matches"/>, highest first,
    /// and stores its voiceprint if it is to be.
    /// </summary>
    public void Hear(IReadOnlyList<Match> matches, float[] voiceprint, float seconds) => Store(Decide(matches, voiceprint, seconds));

    Storing Decide(IReadOnlyList<Match> matches, float[] voiceprint, float seconds)
    {
        foreach (var match in matches)
            knownUsers.Add(match.user);
        var best = matches.Count > 0 ? matches[0] : null;
        var zone = best != null ? zoneOf(best.score) : Zone.Below;
        var sureOfAnother = seconds >= MinSeconds && zone == Zone.Sure && best.user != User;

        var heard = new Heard(voiceprint, seconds, matches);
        if (collectingForUser && !sureOfAnother)
            return Collect(heard);
        if (seconds < MinSeconds)
            return Collecting ? Collect(heard) : null;

        switch (zone)
        {
            case Zone.Sure:
                SetUser(best.user);
                return Checked(best.user, new[] { heard });
            case Zone.Unsure:
                unsureOf = User ?? best.user;
                return Collect(heard);
            default:
                unsureOf = null;
                if (IsGuest)
                    return null;
                if (User != null)
                    SetUser(null);
                return Collect(heard);
        }
    }

    /// <summary>
    /// The storing check (#206): whether a voiceprint with these <paramref name="matches"/> may be added to
    /// <paramref name="user"/>'s. For a user with a stored voiceprint, their match must be sure and no other user's
    /// higher; for a new user, no other user's match may be sure.
    /// </summary>
    bool Accepts(string user, IReadOnlyList<Match> matches)
    {
        bool IsUser(Match m) => string.Equals(m.user, user, StringComparison.OrdinalIgnoreCase);
        var others = matches.Where(m => !IsUser(m));
        if (!knownUsers.Contains(user))
            return !others.Any(m => zoneOf(m.score) == Zone.Sure);
        var own = matches.FirstOrDefault(IsUser);
        return own != null && zoneOf(own.score) == Zone.Sure && !others.Any(m => m.score > own.score);
    }

    // The voiceprints to store for the user: those that pass the storing check; the others are rejected.
    Storing Checked(string user, IReadOnlyList<Heard> utterances)
    {
        var accepted = new List<Heard>();
        var rejected = new List<float[]>();
        foreach (var u in utterances)
        {
            if (Accepts(user, u.Matches))
                accepted.Add(u);
            else
                rejected.Add(u.Voiceprint);
        }
        return new Storing(user, accepted, rejected, !knownUsers.Contains(user));
    }

    /// <summary>
    /// Who speaks, as the agent found out and reported. With consent the user is <paramref name="name"/>, and the collected
    /// voiceprints are stored for them; a new user without any gets their next ones. Without consent the user is a
    /// guest and nothing is stored.
    /// </summary>
    public void Introduce(string name, bool consent) => Store(Settle(name, consent));

    Storing Settle(string name, bool consent)
    {
        if (!consent)
        {
            Settled?.Invoke(null);
            SetUser(null);
            IsGuest = true;
            return null;
        }
        var known = knownUsers.FirstOrDefault(u => string.Equals(u, name, StringComparison.OrdinalIgnoreCase));
        Settled?.Invoke(known ?? name);
        var toStore = collected.ToList();
        SetUser(known ?? name);
        if (known != null)
            return toStore.Count > 0 ? Checked(known, toStore) : null;
        collected.AddRange(toStore);
        collectingForUser = true;
        return Collect(new Heard(null, 0, null));
    }

    // Gives back voiceprints whose storing failed. Those of a new user who is still the user are collected again and
    // stored with their next utterance; others are dropped.
    void Restore(Storing storing)
    {
        if (storing.User != User || knownUsers.Contains(storing.User))
            return;
        collected.InsertRange(0, storing.Utterances);
        collectingForUser = true;
    }

    /// <summary>After a long silence a guest becomes an unknown voice: someone else may have taken over.</summary>
    public void AfterLongSilence()
    {
        if (IsGuest)
            SetUser(null);
    }

    /// <summary>Makes <paramref name="user"/> the user by hand, or the voice unknown with null; nothing is stored.</summary>
    public void Choose(string user) => SetUser(user);

    /// <summary>
    /// Deletes the user's voiceprint, and their user memory on the gateway, through the voice analysis server. If they are the user, the
    /// voice becomes unknown at once, so the next utterance starts an introduction; if the cue asks about them, it no
    /// longer does. The result or the error is in <see cref="StoreStatus"/>; then the stored users are listed again.
    /// </summary>
    public async Awaitable DeleteAsync(string user)
    {
        if (voiceAnalysisServer == null)
            return;
        try
        {
            var deleted = await voiceAnalysisServer.DeleteAsync(user);
            Forget(deleted);
            UserDeleted?.Invoke(deleted);
            StoreStatus = $"Deleted {deleted}'s voiceprint and user memory.";
        }
        catch (Exception e)
        {
            StoreStatus = e.Message;
            AppLog.Warn("Voice analysis server: " + e.Message);
        }
        ListStoredUsers();
    }

    /// <summary>Lists the stored users, and again every <see cref="ListRetrySeconds"/> while that fails.</summary>
    public void Start() => ListStoredUsers();

    // Asks the voice analysis server for the stored users, who are known from then on. If that fails, it says so in
    // StoredUsersError and asks again after a while. Asked for while it is listing, it lists again afterwards.
    async void ListStoredUsers()
    {
        if (voiceAnalysisServer == null || stop.IsCancellationRequested)
            return;
        if (listing)
        {
            listAgain = true;
            return;
        }
        listing = true;
        try
        {
            do
            {
                listAgain = false;
                try
                {
                    StoredUsers = await voiceAnalysisServer.ListUsersAsync();
                    StoredUsersError = null;
                    knownUsers.UnionWith(StoredUsers.Select(u => u.user));
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    StoredUsers = null;
                    StoredUsersError = StoredUsersUnavailable;
                    AppLog.Warn("Voice analysis server: " + e.Message);
                    await Awaitable.WaitForSecondsAsync(listRetrySeconds, stop.Token);
                    listAgain = true;
                }
            } while (listAgain && !stop.IsCancellationRequested);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            listing = false;
        }
    }

    // Adds the voiceprints to their user on the voice analysis server, created if needed; the result or the error is in
    // StoreStatus. After an error they are given back, to try again with a new user's next utterance.
    // Voiceprints the storing check rejected are only reported, in StoreStatus and through Stored.
    async void Store(Storing storing)
    {
        if (storing == null || voiceAnalysisServer == null)
            return;
        var n = storing.Utterances.Count;
        var rejected = storing.Rejected.Count;
        var why = RejectedWhy(storing.User, storing.NewUser);
        if (n == 0)
        {
            if (rejected == 0)
                return;
            StoreStatus = StoredNone(storing.User, rejected, why);
            Stored?.Invoke(storing.User, Array.Empty<float[]>(), storing.Rejected);
            return;
        }
        try
        {
            var count = await voiceAnalysisServer.StoreAsync(storing.User, storing.Voiceprints);
            StoreStatus = rejected == 0 ? StoredAll(storing.User, n, count) : StoredSome(storing.User, n, n + rejected, count, rejected, why);
            Stored?.Invoke(storing.User, storing.Voiceprints, storing.Rejected);
            ListStoredUsers();
        }
        catch (Exception e)
        {
            StoreStatus = e.Message;
            AppLog.Warn("Voice analysis server: " + e.Message);
            Restore(storing);
        }
    }

    /// <summary>Raised with the stored name after a user's user memory and voiceprint were deleted.</summary>
    public event Action<string> UserDeleted;

    // Forgets a user whose voiceprint was deleted.
    void Forget(string user)
    {
        knownUsers.Remove(user);
        if (string.Equals(User, user, StringComparison.OrdinalIgnoreCase))
            SetUser(null);
        else if (string.Equals(unsureOf, user, StringComparison.OrdinalIgnoreCase))
            unsureOf = null;
    }

    /// <summary>Throws the collected voiceprints away.</summary>
    public void Discard()
    {
        Settled?.Invoke(null);
        collected.Clear();
    }

    void SetUser(string user)
    {
        User = user;
        IsGuest = false;
        unsureOf = null;
        collectingForUser = false;
        collected.Clear();
    }

    static string Voiceprints(int n) => $"{n} voiceprint{(n == 1 ? "" : "s")}";

    /// <summary>The <see cref="StoreStatus"/> after all <paramref name="n"/> voiceprints were stored; the user has <paramref name="count"/> now.</summary>
    public static string StoredAll(string user, int n, int count) => $"Stored {Voiceprints(n)} as {user}, {count} in all.";

    /// <summary>The <see cref="StoreStatus"/> after the storing check let <paramref name="n"/> of <paramref name="total"/> voiceprints pass.</summary>
    public static string StoredSome(string user, int n, int total, int count, int rejected, string why) =>
        $"Stored {n} of {Voiceprints(total)} as {user}, {count} in all. {rejected} rejected: {why}";

    /// <summary>The <see cref="StoreStatus"/> after the storing check rejected all <paramref name="total"/> voiceprints.</summary>
    public static string StoredNone(string user, int total, string why) => $"Stored none of {Voiceprints(total)} as {user}: {why}";

    /// <summary>Why the storing check rejects a voiceprint: for a stored user, a match not sure or below another's; for a new one, a sure match of another user.</summary>
    public static string RejectedWhy(string user, bool newUser) =>
        newUser ? "a sure match of another user." : $"not sure for {user}, or closer to another user.";

    // Adds the voiceprint (if any, and long enough) to the collection; a new user's collection is stored at once. If the
    // storing check rejects all of it, the new user's next voiceprints are stored instead.
    Storing Collect(Heard heard)
    {
        if (heard.Voiceprint != null && heard.Seconds >= MinCollectSeconds)
            collected.Add(heard);
        if (!collectingForUser || collected.Count == 0)
            return null;
        var storing = Checked(User, collected.ToList());
        collected.Clear();
        collectingForUser = storing.Utterances.Count == 0;
        return storing;
    }
}
