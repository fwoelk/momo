using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// DesktopScene, the dev scene (#101). Only the input and wiring layer: that mouse and keyboard reach the shared
/// windows. The core logic behind them is covered by XRClaw.Tests.
/// </summary>
public class DesktopSceneTests
{
    ConversationCoordinator view;

    // The agent does not open the conversation: without a gateway that would fail and log an error.
    static void TurnOffTheOpening(Scene scene, LoadSceneMode mode) =>
        typeof(ConversationCoordinator).GetField("openAtStart", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(Object.FindAnyObjectByType<ConversationCoordinator>(), false);

    [UnitySetUp]
    public IEnumerator LoadDesktopScene()
    {
        // ServiceCheck would leave Play mode when a service of the laptop is not running; sceneLoaded comes before its Start.
        void RemoveServiceCheck(Scene scene, LoadSceneMode mode) => Object.DestroyImmediate(Object.FindAnyObjectByType<ServiceCheck>());
        SceneManager.sceneLoaded += RemoveServiceCheck;
        SceneManager.sceneLoaded += TurnOffTheOpening;
        yield return SceneManager.LoadSceneAsync("DesktopScene");
        SceneManager.sceneLoaded -= RemoveServiceCheck;
        SceneManager.sceneLoaded -= TurnOffTheOpening;
        yield return null;   // Start of the scene's components
        view = Object.FindAnyObjectByType<ConversationCoordinator>();
    }

    // Clicks what lies under the middle of the object, as the Event System finds it from the camera.
    GameObject Click(Transform target)
    {
        var camera = Camera.main;
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = camera.WorldToScreenPoint(target.GetComponent<RectTransform>().TransformPoint(((RectTransform)target).rect.center))
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        Assert.That(hits, Is.Not.Empty, $"nothing is under {target.name}");
        pointer.pointerPress = hits[0].gameObject;
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
        return hits[0].gameObject;
    }

    [Test]
    public void TheDesktopEventSystem_IsTheOnlyOne_AndHasNoHeadsetInputModule()
    {
        var eventSystems = Object.FindObjectsByType<EventSystem>();

        Assert.That(eventSystems.Length, Is.EqualTo(1));
        Assert.That(eventSystems[0].GetComponent<InputSystemUIInputModule>(), Is.Not.Null);
        Assert.That(Object.FindObjectsByType<XRUIInputModule>(), Is.Empty);
    }

    [Test]
    public void TheDesktopScene_StartsAsTheHeadsetScene_Momo_Trusting_AndTheSettingsWindowOpenOnEmotion()
    {
        Assert.That(Object.FindAnyObjectByType<EmotionInput>().EmotionCategory, Is.EqualTo("trust"));
        Assert.That(view.ChatWindow.Open, Is.True);
        Assert.That(view.SettingsWindow.Open, Is.True);
        Assert.That(view.SettingsWindow.Tab, Is.EqualTo(SettingsWindowTab.Affect));
    }

    [Test]
    public void TheDesktopScene_StartsWithoutTheInteractionSimulator()
    {
        // The XRI loader skips the test runner's scene, so the setting that keeps it from starting in a played
        // DesktopScene is checked as well as the result. Only XRScene starts the simulator, by EditorInteractionSimulator.
        var settings = Resources.Load<ScriptableObject>("XRDeviceSimulatorSettings");   // its class is internal to XRI
        Assert.That(settings.GetType().GetProperty("automaticallyInstantiateSimulatorPrefab", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(settings), Is.False);
        Assert.That(XRInteractionSimulator.instance, Is.Null);
    }

    [Test]
    public void TheDesktopScene_HasNoServiceRecovery_ItQuitsWhenAServiceIsMissing()
    {
        // ServiceCheck, which quits, was removed by the setup; the headset's ServiceRecovery never belongs here (#103).
        Assert.That(Object.FindAnyObjectByType<ServiceRecovery>(), Is.Null);
    }

    // The mouse reaches the status window, a UI Toolkit panel (#276, #275), through the camera: the panel input configuration takes the
    // main camera as the event camera, and the ray from the camera through the mouse position must hit the panel's collider.
    static void AssertMouseReaches<T>(T panel, Vector3 target) where T : Component
    {
        var ray = Camera.main.ScreenPointToRay(Camera.main.WorldToScreenPoint(target));

        Assert.That(Physics.Raycast(ray, out var hit, 10f, ~0, QueryTriggerInteraction.Collide), Is.True);
        Assert.That(hit.collider.GetComponentInParent<T>(), Is.EqualTo(panel));
    }

    static void AssertPanelInput()
    {
        var config = Object.FindAnyObjectByType<UnityEngine.UIElements.PanelInputConfiguration>();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.processWorldSpaceInput, Is.True);
        Assert.That(config.defaultEventCameraIsMainCamera, Is.True);
    }

    static void Click(UnityEngine.UIElements.VisualElement element)
    {
        using var click = UnityEngine.UIElements.ClickEvent.GetPooled();
        click.target = element;
        element.SendEvent(click);
    }

    [UnityTest]
    public IEnumerator TheGear_OpensTheSettingsWindow_WhenClickedWithTheMouse()
    {
        view.SettingsWindow.Open = false;   // it is open at start, as in the headset scene
        var panel = view.StatusWindow.View;
        yield return new WaitUntil(() => panel.Ready);
        yield return null;
        AssertPanelInput();

        var gear = panel.Find("Gear");
        AssertMouseReaches(panel, panel.WorldPoint(panel.Bounds("Gear").center));
        Click(gear);

        Assert.That(view.SettingsWindow.Open, Is.True);
    }

    // The close button lies in the pill of the title bar, a panel of its own, which the pointer must be over (#125).
    [UnityTest]
    public IEnumerator TheCloseButton_ClosesTheApp_WhenClickedWithTheMouse()
    {
        var closed = 0;
        view.CloseApp = () => closed++;
        var bar = view.StatusWindow.TitleBar;
        yield return new WaitUntil(() => bar.Ready);
        bar.Hover.Enter();
        bar.Hover.Advance(HoverProgress.Widen);
        yield return null;   // the pill is laid out in the next frame
        AssertPanelInput();

        var close = bar.Find(TitleBarView.CloseName);
        AssertMouseReaches(bar, bar.WorldPoint(bar.Bounds(TitleBarView.CloseName).center));
        Click(close);

        Assert.That(closed, Is.EqualTo(1));
    }

    // The Text/Voice button lies in the chat window, a UI Toolkit panel (#277).
    [UnityTest]
    public IEnumerator TheModeButton_SwitchesToTextMode_WhenClickedWithTheMouse()
    {
        Assert.That(view.Mode, Is.EqualTo(InteractionMode.Voice));
        var panel = view.ChatWindow.View;
        yield return new WaitUntil(() => panel.Ready);
        yield return null;
        AssertPanelInput();

        AssertMouseReaches(panel, panel.WorldPoint(panel.Bounds("Mode").center));
        Click(panel.Find("Mode"));

        Assert.That(view.Mode, Is.EqualTo(InteractionMode.Text));
    }
}
