using NUnit.Framework;

public class SpokenTextTests
{
    [Test]
    public void ForDisplay_RemovesMarkdownAndKeepsTheText()
    {
        Assert.That(SpokenText.ForDisplay("Bottom line: **no significant rain** this afternoon."),
            Is.EqualTo("Bottom line: no significant rain this afternoon."));
        Assert.That(SpokenText.ForDisplay("## Forecast\n- cloudy\n* windy\n• cold"), Is.EqualTo("Forecast\ncloudy\nwindy\ncold"));
        Assert.That(SpokenText.ForDisplay("See [the forecast](https://example.org/x) and `metservice`, *really*."),
            Is.EqualTo("See the forecast and metservice, really."));
        Assert.That(SpokenText.ForDisplay("__Yes__, it is."), Is.EqualTo("Yes, it is."));
    }

    [Test]
    public void ForDisplay_KeepsWhatOnlyLooksLikeMarkdown()
    {
        Assert.That(SpokenText.ForDisplay("Two * three is six."), Is.EqualTo("Two * three is six."));
        Assert.That(SpokenText.ForDisplay("It is 10°C, 30% rain - maybe."), Is.EqualTo("It is 10°C, 30% rain - maybe."));
        Assert.That(SpokenText.ForDisplay("Hi Anna!\n[user: Anna, consent: yes]"), Is.EqualTo("Hi Anna!\n[user: Anna, consent: yes]"));
    }

    // #53: italics cut between their marks, as a reply is when it is spoken while it streams.
    [Test]
    public void ForSpeech_ItalicsSplitBetweenPieces_LeaveNoAsterisk()
    {
        Assert.That(SpokenText.ForSpeech("*It is sunny."), Is.EqualTo("It is sunny."));
        Assert.That(SpokenText.ForSpeech("No rain at all*"), Is.EqualTo("No rain at all"));
        Assert.That(SpokenText.ForSpeech("Two * three is six."), Is.EqualTo("Two * three is six."));
    }

    [Test]
    public void ForDisplay_RemovesEmoji()
    {
        Assert.That(SpokenText.ForDisplay("You're good to head out! 🙂"), Is.EqualTo("You're good to head out!"));
        Assert.That(SpokenText.ForDisplay("Sunny ☀️ and warm 👍🏽."), Is.EqualTo("Sunny and warm."));
        Assert.That(SpokenText.ForDisplay("🙂"), Is.EqualTo(""));
    }

    [Test]
    public void ForSpeech_WritesSymbolsOutInEnglish()
    {
        Assert.That(SpokenText.ForSpeech("**Only 10°C**, a 10% chance of rain."), Is.EqualTo("Only 10 degrees, a 10 percent chance of rain."));
        Assert.That(SpokenText.ForSpeech("It is 50 °F & windy at 30 km/h."), Is.EqualTo("It is 50 degrees Fahrenheit and windy at 30 kilometres per hour."));
    }

    // A dash is spoken as a comma: with some style instructions the model runs on for minutes after it (#198).
    [TestCase("I'm doing well, thank you — but I don't recognise this voice.", "I'm doing well, thank you, but I don't recognise this voice.")]
    [TestCase("Wait—what?", "Wait, what?")]
    [TestCase("Wait — what? — Really.", "Wait, what? Really.")]
    [TestCase("Fine – if you say so.", "Fine, if you say so.")]
    [TestCase("— Hello.", "Hello.")]
    public void ForSpeech_SpeaksADashAsAComma(string text, string spoken)
    {
        Assert.That(SpokenText.ForSpeech(text), Is.EqualTo(spoken));
    }

    [TestCase("A range like 3–5 stays.")]
    [TestCase("Well-known, state-of-the-art.")]
    [TestCase("Nothing to change here.")]
    [TestCase("")]
    public void ForSpeech_LeavesOtherTextAsItIs(string text)
    {
        Assert.That(SpokenText.ForSpeech(text), Is.EqualTo(text));
    }
}
