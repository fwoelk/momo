using System;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>
/// When hints show (#270): after the pointer has rested on an element for the hint delay, sooner while skimming, and not while the
/// element is used. Two panels stand for two windows; the clock is stepped, not waited for.
/// </summary>
public class PanelHintDelayTests
{
    PanelSettings settings;
    GameObject chatWindow, statusWindow;
    VisualElement mode, send, mic;
    PanelHint chat, status;
    Func<float> clock;
    float now;

    [SetUp]
    public void SetUp()
    {
        clock = PanelHint.Clock;
        now = 100;
        PanelHint.Clock = () => now;
        PanelHint.Reset();
        settings = ScriptableObject.CreateInstance<PanelSettings>();
        (chatWindow, chat) = Window("Mode", "Send");
        (statusWindow, status) = Window("Mic");
        mode = Root(chatWindow).Q("Mode");
        send = Root(chatWindow).Q("Send");
        mic = Root(statusWindow).Q("Mic");
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(chatWindow);
        Object.DestroyImmediate(statusWindow);
        Object.DestroyImmediate(settings);
        PanelHint.Reset();
        PanelHint.Clock = clock;
    }

    static VisualElement Root(GameObject window) => window.GetComponent<UIDocument>().rootVisualElement;

    (GameObject, PanelHint) Window(params string[] elements)
    {
        var window = new GameObject("Window");
        window.SetActive(false);
        window.AddComponent<UIDocument>().panelSettings = settings;
        window.SetActive(true);
        var area = new VisualElement();
        foreach (var name in elements)
            area.Add(new VisualElement { name = name, tooltip = name + " hint" });
        Root(window).Add(area);
        Root(window).Add(new Label { name = PanelHint.HintName });
        return (window, new PanelHint(Root(window), area));
    }

    static void Enter(VisualElement element) => TestUtil.Send<PointerEnterEvent>(element);
    static void Leave(VisualElement element) => TestUtil.Send<PointerLeaveEvent>(element);

    // Lets the time pass, as the panel does every frame.
    void Pass(float seconds)
    {
        now += seconds;
        PanelHint.Tick();
    }

    [Test]
    public void AHint_ShowsOnceThePointerHasBeenOnTheElementForASecond()
    {
        Enter(mode);
        Pass(0.95f);
        Assert.That(chat.Text, Is.Null);

        Pass(0.1f);
        Assert.That(chat.Text, Is.EqualTo("Mode hint"));
    }

    [Test]
    public void LeavingBeforeTheDelayIsOver_CancelsTheHint_AndLeavingAfterHidesItAtOnce()
    {
        Enter(mode);
        Pass(0.95f);
        Leave(mode);
        Pass(2);
        Assert.That(chat.Text, Is.Null, "left too early");

        Enter(mode);
        Pass(1.05f);
        Assert.That(chat.Text, Is.Not.Null);
        Leave(mode);
        Assert.That(chat.Text, Is.Null, "no linger");
    }

    [Test]
    public void APress_CancelsThePendingHint_AndHidesTheOneShown_UntilThePointerEntersAgain()
    {
        Enter(mode);
        Pass(0.2f);
        TestUtil.Send<PointerDownEvent>(mode);
        Pass(2);
        Assert.That(chat.Text, Is.Null, "pending");

        Leave(mode);
        Enter(mode);
        Pass(1.05f);
        Assert.That(chat.Text, Is.Not.Null);
        TestUtil.Send<PointerDownEvent>(mode);
        Assert.That(chat.Text, Is.Null, "shown");
        TestUtil.Send<PointerUpEvent>(mode);
        Pass(2);
        Assert.That(chat.Text, Is.Null, "the release does not bring it back");
    }

    // A slider follows the pointer while it is dragged, over its own edge and over other elements.
    [Test]
    public void EnteringWithAButtonHeld_ShowsNoHint()
    {
        using (var e = PointerEnterEvent.GetPooled())
        {
            typeof(PointerEventBase<PointerEnterEvent>).GetProperty(nameof(e.pressedButtons)).SetValue(e, 1);
            e.target = mode;
            mode.SendEvent(e);
        }
        Pass(2);

        Assert.That(chat.Text, Is.Null);
    }

    // Shows the hint of Mode and leaves it.
    void SeeOneHint()
    {
        Enter(mode);
        Pass(1.05f);
        Assert.That(chat.Text, Is.EqualTo("Mode hint"));
        Leave(mode);
    }

    [Test]
    public void Skimming_TheNextHintShowsAfterATenthOfASecond_InAnotherWindowToo()
    {
        SeeOneHint();
        Pass(0.3f);
        Enter(send);
        Pass(0.05f);
        Assert.That(chat.Text, Is.Null);
        Pass(0.07f);
        Assert.That(chat.Text, Is.EqualTo("Send hint"));
        Leave(send);

        Enter(mic);
        Pass(0.12f);
        Assert.That(status.Text, Is.EqualTo("Mic hint"));
    }

    [Test]
    public void Skimming_EndsHalfASecondAfterTheLastHintHid()
    {
        SeeOneHint();
        Pass(0.55f);

        Enter(send);
        Pass(0.95f);
        Assert.That(chat.Text, Is.Null);
        Pass(0.1f);
        Assert.That(chat.Text, Is.EqualTo("Send hint"));
    }

    [Test]
    public void Skimming_EndsWithAPress()
    {
        Enter(mode);
        Pass(1.05f);
        TestUtil.Send<PointerDownEvent>(mode);
        Leave(mode);

        Enter(send);
        Pass(0.95f);
        Assert.That(chat.Text, Is.Null);
        Pass(0.1f);
        Assert.That(chat.Text, Is.EqualTo("Send hint"));
    }

    // Two controllers can point at two windows.
    [Test]
    public void AHintInOneWindow_HidesTheOneInAnother()
    {
        Enter(mode);
        Pass(1.05f);
        Enter(mic);
        Pass(1.05f);

        Assert.That(status.Text, Is.EqualTo("Mic hint"));
        Assert.That(chat.Text, Is.Null);
    }

    [Test]
    public void AWindowThatCloses_TakesItsPendingHintAlong()
    {
        Enter(mode);
        chatWindow.SetActive(false);
        Pass(2);

        Assert.That(chat.Text, Is.Null);
    }

    [Test]
    public async Task ThePanelShowsThePendingHintByItself()
    {
        PanelHint.Clock = clock;
        var entered = clock();
        Enter(mode);

        await TestUtil.WaitUntil(() => chat.Text != null);

        Assert.That(clock() - entered, Is.GreaterThanOrEqualTo(1));
    }

    // The chat window's input field has no hint.
    [Test]
    public void Skimming_EndsWithAPressOnAnElementWithoutAHint()
    {
        var input = new VisualElement();
        mode.parent.Add(input);
        SeeOneHint();
        TestUtil.Send<PointerDownEvent>(input);

        Enter(send);
        Pass(0.95f);

        Assert.That(chat.Text, Is.Null);
    }

    // The Play button in a row of the VAD tab: the pointer is still on the row when it leaves the button, and the row gets no new enter event.
    [Test]
    public void LeavingAnElementInsideAnother_ShowsTheHintOfTheOuterOne()
    {
        var play = new VisualElement { name = "Play", tooltip = "Play hint" };
        mode.Add(play);
        chat.Watch(play);
        Enter(mode);
        Enter(play);
        Pass(1.05f);
        Assert.That(chat.Text, Is.EqualTo("Play hint"));

        Leave(play);
        Pass(0.12f);
        Assert.That(chat.Text, Is.EqualTo("Mode hint"));

        Leave(mode);
        Enter(mode);
        Enter(play);
        Leave(play);
        Leave(mode);
        Pass(2);
        Assert.That(chat.Text, Is.Null, "left both");
    }
}
