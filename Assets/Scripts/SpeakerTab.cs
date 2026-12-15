using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The Speaker tab of the <see cref="SettingsWindow"/> (#206): everything about speaker recognition, in sections:
/// <list type="bullet">
/// <item>Momo thinks she talks to: the speaker of the cue (<see cref="UserRecognition.Speaker"/>), and Force unknown, which makes
/// the voice unknown by hand (<see cref="UserRecognition.Choose"/> with null).</item>
/// <item>Voice recognition, with the conversation's recognition (#262): the length and first words of the last utterance, its
/// <see cref="ShownMatches"/> best matches among the stored users, each with a bar, the score and a chip of its zone, and the
/// voiceprints collected while the voice is unknown or unsure; greyed out in text mode.</item>
/// <item>Thresholds: two sliders for <see cref="SpeakerThresholds.SureFrom"/> and <see cref="SpeakerThresholds.UnknownBelow"/>,
/// a strip of the three zones they make, how storing is checked, and Reset defaults. A change is saved when the slider is let go.</item>
/// <item>Stored users: each with their number of voiceprints and a Delete button, which asks <see cref="DeleteQuestion"/> first
/// and deletes their voiceprint and user memory after Yes; below them the error of listing them or the result of storing
/// (with the voiceprints the storing check rejected) or deleting one.</item>
/// <item>Introduce the voice, only where the user can type (the desktop, #91): a field for a name, Introduce, which stores the
/// voiceprints collected while the voice is unknown under that name with consent, as the agent's report would, and Discard,
/// which drops them.</item>
/// </list>
/// The tab exists only with user recognition (a voice analysis server). Its page "Speaker" is in <c>SettingsWindow.uxml</c>, with
/// the hints as tooltips; the stored users and the question are rows from templates. It draws into each new tree of the panel
/// again, the name typed and the question asked included.
/// </summary>
public class SpeakerTab
{
    /// <summary>The names the tab looks up in the UXML.</summary>
    public const string PageName = "Speaker", SliderName = "Slider";
    /// <summary>The titles of the sections, as the UXML has them.</summary>
    public const string TalksToTitle = "Momo thinks she talks to";
    public const string RecognitionTitle = "Voice recognition";
    public const string ThresholdsTitle = "Thresholds";
    public const string StoredTitle = "Stored users";
    public const string IntroduceTitle = "Introduce the voice";
    /// <summary>The labels of the button that deletes a stored user, and of the answers to <see cref="DeleteQuestion"/>, as the templates have them.</summary>
    public const string DeleteLabel = "Delete";
    public const string YesLabel = "Yes";
    public const string NoLabel = "No";
    /// <summary>The label of the button that introduces the unknown voice under the typed name.</summary>
    public const string IntroduceLabel = "Introduce";
    /// <summary>The label of the button that drops the voiceprints collected while the voice is unknown.</summary>
    public const string DiscardLabel = "Discard";
    /// <summary>The placeholder of the field for the name.</summary>
    public const string NamePlaceholder = "Name...";
    /// <summary>How many of the best matches Voice recognition shows: the rows written out in the UXML.</summary>
    public const int ShownMatches = 3;
    /// <summary>How many words of the last utterance Voice recognition shows.</summary>
    public const int ShownWords = 3;

    /// <summary>The elements the tab looks up in its page.</summary>
    public static readonly string[] ElementPaths = new[]
        {
            "TalksTo/Title", "TalksTo/Value", "TalksTo/ForceUnknown",
            "Recognition/Title", "Recognition/Utterance", "Recognition/Collected",
            "Thresholds/Title", "Thresholds/SureFrom/" + SliderName, "Thresholds/SureFrom/Value",
            "Thresholds/UnknownBelow/" + SliderName, "Thresholds/UnknownBelow/Value",
            "Thresholds/Zones/Below", "Thresholds/Zones/Unsure", "Thresholds/Zones/Sure", "Thresholds/ResetRow/Reset",
            "Stored/Title", "Stored/Users", "Stored/Status", "Introduce/Title", "Introduce/Row/Name", "Introduce/Row/" + IntroduceLabel, "Introduce/Row/" + DiscardLabel,
        }
        .Concat(Enumerable.Range(0, ShownMatches).SelectMany(i => new[] { "User", "Bar/Fill", "Score", "Zone" }.Select(p => $"Recognition/Match{i}/{p}")))
        .ToArray();

    /// <summary>The first line of Voice recognition: the length of the utterance and its first <see cref="ShownWords"/> words.</summary>
    public static string UtteranceLine(float seconds, string words)
    {
        var line = $"Utterance of {seconds:0.0} s";
        var all = (words ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (all.Length == 0)
            return line;
        return line + ": \"" + string.Join(" ", all.Take(ShownWords)) + (all.Length > ShownWords ? " …" : "") + "\"";
    }

    /// <summary>The last line of Voice recognition: the voiceprints collected while the voice is unknown or unsure.</summary>
    public static string Collected(int count, float seconds) =>
        $"Collected: {count} utterance{(count == 1 ? "" : "s")}, {seconds:0.0} s";

    /// <summary>What the tab asks before it deletes <paramref name="user"/>.</summary>
    public static string DeleteQuestion(string user) =>
        $"Delete {user}'s voiceprint and user memory? Momo won't recognize them and forgets what it noted about them. " +
        "What they said stays in Momo's conversation and daily notes.";

    /// <summary>The class of a zone, for the match chips and fills and the zone strip.</summary>
    public static string ZoneClass(UserRecognition.Zone zone) => "zone--" + zone.ToString().ToLowerInvariant();

    const string DimClass = "text--dim";

    readonly SettingsWindowView view;
    readonly UserRecognition users;
    readonly Pipeline turns;   // null without the recognition
    readonly SpeakerThresholds thresholds;
    readonly Func<bool> voiceMode;
    readonly bool introduceByHand;
    readonly Action save;
    // The elements of the tree bound now; null until one is.
    VisualElement talksTo, recognition, stored, storedUsers, introduce, forceUnknown;
    Label storedStatus, talksToValue, utterance, collected, sureValue, unknownValue;
    Slider sureSlider, unknownSlider;
    VisualElement zoneBelow, zoneUnsure, zoneSure;
    TextField nameField;
    VisualElement introduceButton, discardButton;
    bool updating;   // the sliders are being set by the tab, not dragged
    string typedName = "";
    string TypedName => typedName.Trim();
    bool storedShown;   // whether the rows of the stored users are drawn in the tree bound now
    UserRecognition.StoredUser[] shownUsers;
    string shownStatus;
    string deleteAsked;   // the stored user whose deletion waits for Yes; null if none
    string shownAsked;

    /// <summary>
    /// Builds the tab into the page "Speaker" of <paramref name="view"/>. <paramref name="turns"/>, whose
    /// <see cref="Pipeline.UserRecognition"/> are <paramref name="users"/>, keeps the Voice recognition section;
    /// <paramref name="voiceMode"/> says whether the interaction mode is voice; <paramref name="introduceByHand"/> keeps the
    /// Introduce section, where the user can type; <paramref name="save"/>, if any, saves the thresholds when they were changed.
    /// </summary>
    public SpeakerTab(SettingsWindowView view, UserRecognition users, Pipeline turns, SpeakerThresholds thresholds, Func<bool> voiceMode,
        bool introduceByHand, Action save = null)
    {
        this.view = view;
        this.users = users ?? throw new ArgumentNullException(nameof(users));
        this.turns = turns;
        this.thresholds = thresholds;
        this.voiceMode = voiceMode;
        this.introduceByHand = introduceByHand;
        this.save = save;
        view.Bound += Bind;
        if (view.Ready)
            Bind();
    }

    VisualElement Page => view.Find(PageName);

    // Finds the sections in the new tree, removes those the tab does not have, and draws everything again on the next Refresh.
    void Bind()
    {
        var page = Page;
        talksTo = SettingsWindowView.FindIn(page, "TalksTo");
        talksToValue = (Label)SettingsWindowView.FindIn(talksTo, "Value");
        forceUnknown = SettingsWindowView.FindIn(talksTo, "ForceUnknown");
        SettingsWindowView.OnClick(forceUnknown, () => users.Choose(null));

        recognition = Kept(page, "Recognition", turns != null);
        if (recognition != null)
        {
            utterance = (Label)SettingsWindowView.FindIn(recognition, "Utterance");
            collected = (Label)SettingsWindowView.FindIn(recognition, "Collected");
        }

        sureSlider = BindSlider(page, "SureFrom", value => thresholds.Set(value, thresholds.UnknownBelow));
        unknownSlider = BindSlider(page, "UnknownBelow", value => thresholds.Set(Mathf.Max(thresholds.SureFrom, value), value));
        sureValue = (Label)SettingsWindowView.FindIn(page, "Thresholds/SureFrom/Value");
        unknownValue = (Label)SettingsWindowView.FindIn(page, "Thresholds/UnknownBelow/Value");
        zoneBelow = SettingsWindowView.FindIn(page, "Thresholds/Zones/Below");
        zoneUnsure = SettingsWindowView.FindIn(page, "Thresholds/Zones/Unsure");
        zoneSure = SettingsWindowView.FindIn(page, "Thresholds/Zones/Sure");
        SettingsWindowView.OnClick(SettingsWindowView.FindIn(page, "Thresholds/ResetRow/Reset"), () =>
        {
            thresholds.Reset();
            save?.Invoke();
            Refresh();
        });

        stored = SettingsWindowView.FindIn(page, "Stored");
        storedUsers = SettingsWindowView.FindIn(stored, "Users");
        storedStatus = (Label)SettingsWindowView.FindIn(stored, "Status");
        storedShown = false;
        introduce = Kept(page, "Introduce", introduceByHand);
        if (introduce != null)
        {
            nameField = (TextField)SettingsWindowView.FindIn(introduce, "Row/Name");
            nameField.SetValueWithoutNotify(typedName);
            nameField.RegisterValueChangedCallback(e =>
            {
                typedName = e.newValue;
                ShowEmpty();
            });
            ShowEmpty();
            introduceButton = SettingsWindowView.FindIn(introduce, "Row/" + IntroduceLabel);
            discardButton = SettingsWindowView.FindIn(introduce, "Row/" + DiscardLabel);
            SettingsWindowView.OnClick(introduceButton, () => users.Introduce(TypedName, true));
            SettingsWindowView.OnClick(discardButton, users.Discard);
        }
    }

    // The slider of a threshold row, from 0 to 1: it sets the thresholds and shows them while dragged, and saves them when let go.
    Slider BindSlider(VisualElement page, string row, Action<float> set)
    {
        var slider = (Slider)SettingsWindowView.FindIn(page, "Thresholds/" + row + "/" + SliderName);
        slider.lowValue = 0;
        slider.highValue = 1;
        slider.RegisterValueChangedCallback(e =>
        {
            if (updating)
                return;
            set(Mathf.Round(e.newValue * 100) / 100);
            ShowThresholds();
        });
        slider.RegisterCallback<PointerUpEvent>(_ => save?.Invoke());
        return slider;
    }

    // The section named name, or null after removing it where the tab does not have it.
    static VisualElement Kept(VisualElement page, string name, bool kept)
    {
        var section = SettingsWindowView.FindIn(page, name);
        if (kept)
            return section;
        section.RemoveFromHierarchy();
        return null;
    }

    // The placeholder is italic and grey; typed text is not.
    void ShowEmpty() => nameField.EnableInClassList("input--empty", string.IsNullOrEmpty(nameField.value));

    /// <summary>Shows what has changed; call every frame while the tab is shown.</summary>
    public void Refresh()
    {
        if (talksTo == null)
            return;
        var voice = voiceMode();
        SetText(talksToValue, users.Speaker);
        forceUnknown.EnableInClassList(SettingsWindowView.DisabledClass, !voice);
        ShowRecognition(voice);
        ShowThresholds();
        ShowStoredUsers();
        stored.EnableInClassList(SettingsWindowView.DisabledClass, !voice);
        if (introduce == null)
            return;
        introduce.EnableInClassList(SettingsWindowView.DisabledClass, !voice);
        introduceButton.EnableInClassList(SettingsWindowView.DisabledClass, TypedName.Length == 0);
        discardButton.EnableInClassList(SettingsWindowView.DisabledClass, users.CollectedVoiceprints == 0);
        // Typing works while the section is usable: in voice mode, and not while the window is locked.
        SettingsWindowView.EnableWhileUsable(nameField);
    }

    static void SetText(Label label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    void ShowRecognition(bool voice)
    {
        if (recognition == null)
            return;
        recognition.EnableInClassList(DimClass, !voice);
        var last = turns.LastRecognition;
        SetText(utterance, last == null ? UiKit.NotAvailable : UtteranceLine(turns.LastUtteranceSeconds, turns.LastRecognizedText));
        // A user deleted since the utterance is no longer among its matches.
        var storedUsers = users.StoredUsers;
        var matches = last == null ? Array.Empty<UserRecognition.Match>()
            : storedUsers == null ? last.matches
            : last.matches.Where(m => storedUsers.Any(s => s.user == m.user)).ToArray();
        for (var i = 0; i < ShownMatches; i++)
        {
            var row = SettingsWindowView.FindIn(recognition, "Match" + i);
            row.style.display = i < matches.Length ? DisplayStyle.Flex : DisplayStyle.None;
            if (i >= matches.Length)
                continue;
            var match = matches[i];
            var zone = thresholds.ZoneOf(match.score);
            SetText(row.Q<Label>("User"), match.user);
            SetText(row.Q<Label>("Score"), match.score.ToString("0.00"));
            var chip = row.Q<Label>("Zone");
            SetText(chip, zone.ToString().ToLowerInvariant());
            var fill = SettingsWindowView.FindIn(row, "Bar/Fill");
            fill.style.width = Length.Percent(Mathf.Clamp01(match.score) * 100);
            foreach (UserRecognition.Zone z in Enum.GetValues(typeof(UserRecognition.Zone)))
            {
                chip.EnableInClassList(ZoneClass(z), z == zone);
                fill.EnableInClassList(ZoneClass(z), z == zone);
            }
        }
        SetText(collected, Collected(users.CollectedVoiceprints, users.CollectedSeconds));
    }

    void ShowThresholds()
    {
        updating = true;
        try
        {
            if (!Mathf.Approximately(sureSlider.value, thresholds.SureFrom))
                sureSlider.SetValueWithoutNotify(thresholds.SureFrom);
            if (!Mathf.Approximately(unknownSlider.value, thresholds.UnknownBelow))
                unknownSlider.SetValueWithoutNotify(thresholds.UnknownBelow);
        }
        finally
        {
            updating = false;
        }
        SettingsWindowView.EnableWhileUsable(sureSlider);
        SettingsWindowView.EnableWhileUsable(unknownSlider);
        SetText(sureValue, thresholds.SureFrom.ToString("0.00"));
        SetText(unknownValue, thresholds.UnknownBelow.ToString("0.00"));
        zoneBelow.style.width = Length.Percent(thresholds.UnknownBelow * 100);
        zoneUnsure.style.width = Length.Percent((thresholds.SureFrom - thresholds.UnknownBelow) * 100);
        zoneSure.style.width = Length.Percent((1 - thresholds.SureFrom) * 100);
    }

    // Draws the rows of the stored users again when they, the question or the status have changed, or the tree is new.
    void ShowStoredUsers()
    {
        var status = users.StoredUsersError ?? users.StoreStatus;
        if (storedShown && shownUsers == users.StoredUsers && shownAsked == deleteAsked && shownStatus == status)
            return;
        storedShown = true;
        shownUsers = users.StoredUsers;
        shownAsked = deleteAsked;
        shownStatus = status;
        view.HideHint();
        storedUsers.Clear();
        foreach (var user in shownUsers ?? Array.Empty<UserRecognition.StoredUser>())
        {
            if (user.user == deleteAsked)
                AddQuestion(user.user);
            else
                AddRow(user);
        }
        storedStatus.text = status ?? "";
        storedStatus.style.display = status != null ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void AddRow(UserRecognition.StoredUser user)
    {
        var row = view.UserTemplate.Instantiate().Q(className: "row");
        row.name = user.user;
        row.Q<Label>("Name").text = user.user;
        row.Q<Label>("Count").text = user.count.ToString();
        SettingsWindowView.OnClick(row.Q(DeleteLabel), () => deleteAsked = user.user);
        storedUsers.Add(row);
        view.WatchHints(row);
    }

    void AddQuestion(string user)
    {
        var question = view.QuestionTemplate.Instantiate().Q(className: "question");
        question.Q<Label>("Text").text = DeleteQuestion(user);
        SettingsWindowView.OnClick(question.Q(YesLabel), () =>
        {
            deleteAsked = null;
            _ = users.DeleteAsync(user);
        });
        SettingsWindowView.OnClick(question.Q(NoLabel), () => deleteAsked = null);
        storedUsers.Add(question);
        view.WatchHints(question);
    }
}
