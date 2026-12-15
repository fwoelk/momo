using NUnit.Framework;
using UnityEngine;

// Waiting snippets follow the language (#352) and with it a lesson's switch (#353).
public class WaitingSnippetsTests
{
    static AudioClip Snippet(string name) => AudioClip.Create(name, 100, 1, 24000, false);

    static AgentVoice.LanguageSnippets InLanguage(string language, params AudioClip[] clips) =>
        new AgentVoice.LanguageSnippets { language = language, clips = clips };

    // WaitingSnippets

    [Test]
    public void For_ALanguageWithClips_ReturnsThem()
    {
        var french = new[] { Snippet("Alors") };

        Assert.That(WaitingSnippets.For("French", new[] { InLanguage("French", french) }, new[] { Snippet("Hmm") }), Is.SameAs(french));
    }

    [Test]
    public void For_ALanguageNotListedOrWithoutClipsOrUnknown_ReturnsTheFallback()
    {
        var english = new[] { Snippet("Hmm") };
        var recorded = new[] { InLanguage("French", Snippet("Alors")), InLanguage("Japanese") };

        Assert.That(WaitingSnippets.For("German", recorded, english), Is.SameAs(english));
        Assert.That(WaitingSnippets.For("Japanese", recorded, english), Is.SameAs(english), "listed, but nothing recorded");
        Assert.That(WaitingSnippets.For(null, recorded, english), Is.SameAs(english));
    }

    // AgentVoice

    [Test]
    public void Reply_FollowsTheVoiceLanguage_AlsoWhenALessonSwitchesIt()
    {
        var sphere = AgentVoiceTests.CreateVoice<QwenTtsServerTTS>(out _, out var tts, out var voice);
        try
        {
            var stt = new SttSettings();
            tts.Settings = new TtsSettings(stt);
            var english = new[] { Snippet("Hmm") };
            var french = new[] { Snippet("Alors") };
            TestUtil.SetField(voice, "waitingSnippets", english);
            TestUtil.SetField(voice, "languageSnippets", new[] { InLanguage("French", french) });
            var lesson = new LessonLanguage(stt, tts.Settings);
            var source = sphere.GetComponent<AudioSource>();

            voice.Reply(withWaitingSnippet: true);
            Assert.That(english, Does.Contain(source.clip));

            lesson.Start("French");
            voice.Reply(withWaitingSnippet: true);
            Assert.That(french, Does.Contain(source.clip));

            lesson.End();
            voice.Reply(withWaitingSnippet: true);
            Assert.That(english, Does.Contain(source.clip));
        }
        finally { Object.Destroy(sphere); }
    }
}
