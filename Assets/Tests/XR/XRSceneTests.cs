using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

/// <summary>
/// XRScene in the Editor, driven by the XR Interaction Simulator (#101). Only the input and wiring layer: the core
/// logic behind it is covered by XRClaw.Tests, without a rig.
/// </summary>
public class XRSceneTests
{
    // The agent does not open the conversation: without a gateway that would fail and log an error.
    static void TurnOffTheOpening(Scene scene, LoadSceneMode mode) =>
        typeof(ConversationCoordinator).GetField("openAtStart", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(Object.FindAnyObjectByType<ConversationCoordinator>(), false);

    XRSimulatedController right, left;

    // Also after a failed assert: the controllers must not reach the next test.
    [TearDown]
    public void RemoveTheControllers()
    {
        if (right != null) InputSystem.RemoveDevice(right);
        if (left != null) InputSystem.RemoveDevice(left);
        right = left = null;
    }

    [UnitySetUp]
    public IEnumerator LoadXRScene()
    {
        SceneManager.sceneLoaded += TurnOffTheOpening;
        yield return SceneManager.LoadSceneAsync("XRScene");
        SceneManager.sceneLoaded -= TurnOffTheOpening;
        yield return null;   // Start of the scene's components
    }

    [Test]
    public void TheHeadsetEventSystem_IsTheOnlyOne_AndHasNoDesktopInputModule()
    {
        var eventSystems = Object.FindObjectsByType<EventSystem>();

        Assert.That(eventSystems.Length, Is.EqualTo(1));
        Assert.That(eventSystems[0].GetComponent<XRUIInputModule>(), Is.Not.Null);
        Assert.That(Object.FindObjectsByType<InputSystemUIInputModule>(), Is.Empty);
    }

    [Test]
    public void AMissingService_ShowsARecoveryMessage_InsteadOfQuitting()
    {
        // ServiceCheck would leave Play mode when a service is down; the headset watches the services and retries (#103).
        Assert.That(Object.FindAnyObjectByType<ServiceRecovery>(), Is.Not.Null);
        Assert.That(Object.FindAnyObjectByType<ServiceCheck>(), Is.Null);
    }

    [Test]
    public void TheConversationHub_SynchronizesTheSharedWorkspaceWithTheGateway()
    {
        var client = Object.FindAnyObjectByType<OpenClawClient>();
        Assert.That(client, Is.Not.Null);
        Assert.That(client.Workspace, Is.Not.Null);
    }

    [UnityTest]
    public IEnumerator TheChatWindow_HasNoInputField_ThatWouldTakeTheSimulatorsKeys()
    {
        // The field takes the keyboard focus again at every refresh, so the simulator's keys (X, Y, [, ], H) end up in it.
        var chat = Object.FindAnyObjectByType<ConversationCoordinator>().ChatWindow.View;
        yield return new WaitUntil(() => chat.Ready);

        Assert.That(chat.Find(ChatWindowView.InputName), Is.Null);
        Assert.That(UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.TextField>(chat.Root).ToList(), Is.Empty);
    }

    // The chat window is a UI Toolkit panel (#277): the ray must hit the panel's collider on the log, which it scrolls.
    [UnityTest]
    public IEnumerator TheChatWindow_IsPointableByTheRig()
    {
        yield return new WaitForSeconds(0.5f);
        var config = Object.FindAnyObjectByType<UnityEngine.UIElements.PanelInputConfiguration>();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.processWorldSpaceInput, Is.True);
        var view = Object.FindAnyObjectByType<ConversationCoordinator>().ChatWindow.View;
        Assert.That(view.Ready, Is.True);
        Assert.That((config.interactionLayers.value & (1 << view.gameObject.layer)) != 0, Is.True, "the panel's layer takes pointer input");

        var target = view.WorldPoint(view.Bounds(ChatWindowView.LogName).center);
        var from = Camera.main.transform.position;

        Assert.That(Physics.Raycast(from, target - from, out var hit, 10f, ~0, QueryTriggerInteraction.Collide), Is.True);
        Assert.That(hit.collider.GetComponentInParent<ChatWindowView>(), Is.EqualTo(view));
    }

    // The status window is a UI Toolkit panel (#276, #275). XRI sends the controller rays and the hand to it through XRUIToolkitManager and the
    // panel input configuration, as in the XRI sample and XRUIToolkit; the ray, from the camera as the simulator aims it at the mouse
    // position, must hit the panel's collider at each button and at a component icon.
    [UnityTest]
    public IEnumerator TheStatusWindowPanel_IsPointableByTheRig_ThroughTheUiToolkitInput()
    {
        yield return new WaitForSeconds(0.5f);
        Assert.That(Object.FindAnyObjectByType<XRUIToolkitManager>(), Is.Not.Null, "XRI's UI Toolkit input");
        var config = Object.FindAnyObjectByType<UnityEngine.UIElements.PanelInputConfiguration>();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.processWorldSpaceInput, Is.True);
        var view = Object.FindAnyObjectByType<ConversationCoordinator>().StatusWindow.View;
        Assert.That(view.Ready, Is.True);
        Assert.That((config.interactionLayers.value & (1 << view.gameObject.layer)) != 0, Is.True, "the panel's layer takes pointer input");

        foreach (var name in new[] { "Gear", "Mic", "Chat", "Agent" })
        {
            var target = view.WorldPoint(view.Bounds(name).center);
            var from = Camera.main.transform.position;

            Assert.That(Physics.Raycast(from, target - from, out var hit, 10f, ~0, QueryTriggerInteraction.Collide), Is.True, name);
            Assert.That(hit.collider.GetComponentInParent<StatusWindowView>(), Is.EqualTo(view), name);
        }
    }

    // The settings window is a UI Toolkit panel (#278, #281): the ray must hit the panel's collider at the tab headers, at a dropdown of the
    // General tab and at the plot of the Affect tab, along the layers the panels take input on: the cube's labels lie on Ignore
    // Raycast, which they leave out.
    [UnityTest]
    public IEnumerator TheSettingsWindowPanel_IsPointableByTheRig_AlsoThroughTheCube()
    {
        var settings = Object.FindAnyObjectByType<ConversationCoordinator>().SettingsWindow;
        settings.Open = true;
        settings.Tab = SettingsWindowTab.Affect;
        yield return new WaitForSeconds(0.5f);
        var config = Object.FindAnyObjectByType<UnityEngine.UIElements.PanelInputConfiguration>();
        var view = settings.View;
        Assert.That(view.Ready, Is.True);
        Assert.That((config.interactionLayers.value & (1 << view.gameObject.layer)) != 0, Is.True, "the panel's layer takes pointer input");
        var from = Camera.main.transform.position;

        foreach (var name in new[] { SettingsWindowView.TabName(SettingsWindowTab.General), SettingsWindowView.TabName(SettingsWindowTab.Affect),
                     "Affect/" + AffectTab.CubePlotPath })
        {
            var target = view.WorldPoint(view.Bounds(name).center);
            Assert.That(Physics.Raycast(from, target - from, out var hit, 10f, config.interactionLayers, QueryTriggerInteraction.Collide), Is.True, name);
            Assert.That(hit.collider.GetComponentInParent<SettingsWindowView>(), Is.EqualTo(view), name);
        }
        settings.Tab = SettingsWindowTab.General;
        yield return null;
        var dropdown = view.WorldPoint(view.Bounds("Model/Dropdown").center);
        Assert.That(Physics.Raycast(from, dropdown - from, out var dropdownHit, 10f, config.interactionLayers, QueryTriggerInteraction.Collide), Is.True);
        Assert.That(dropdownHit.collider.GetComponentInParent<SettingsWindowView>(), Is.EqualTo(view));
        settings.Open = false;
    }

    [UnityTest]
    public IEnumerator TheCloseButton_IsPointableByTheRig()
    {
        yield return new WaitForSeconds(0.5f);
        var bar = Object.FindAnyObjectByType<ConversationCoordinator>().StatusWindow.TitleBar;
        bar.Hover.Enter();
        bar.Hover.Advance(HoverProgress.Widen);
        yield return null;   // the pill is laid out in the next frame
        var config = Object.FindAnyObjectByType<UnityEngine.UIElements.PanelInputConfiguration>();
        Assert.That((config.interactionLayers.value & (1 << bar.gameObject.layer)) != 0, Is.True, "the panel's layer takes pointer input");

        // The title bar is a panel of its own, which the rig points at; a ray from the camera to the close button hits its collider.
        var target = bar.WorldPoint(bar.Bounds(TitleBarView.CloseName).center);
        var from = Camera.main.transform.position;

        Assert.That(Physics.Raycast(from, target - from, out var hit, 10f, ~0, QueryTriggerInteraction.Collide), Is.True);
        Assert.That(hit.collider.GetComponentInParent<TitleBarView>(), Is.EqualTo(bar));
    }

    [UnityTest]
    public IEnumerator TheTitleBarsZone_IsReachedByTheRig_OverItsWholeSize()
    {
        // The old uGUI zone was 260 x 26 px, 16 px below the window's lower edge (#125); the status window's panel reaches below its
        // window for the hint, so its collider must not take the ray first.
        yield return new WaitForSeconds(0.5f);
        var bar = Object.FindAnyObjectByType<ConversationCoordinator>().StatusWindow.TitleBar;
        yield return null;
        var zone = bar.ZoneBounds;
        var from = Camera.main.transform.position;
        var root = Object.FindAnyObjectByType<ConversationCoordinator>().StatusWindow.Root;
        var expected = root.TransformPoint(0, -(TitleBarView.Gap + TitleBarView.PillHeight / 2) * UiKit.MetersPerPixel, 0);
        var actual = bar.WorldPoint(zone.center);
        Assert.That(Vector3.ProjectOnPlane(actual - expected, root.forward).magnitude, Is.LessThan(0.002f),
            $"the zone's center is {(actual - expected) / UiKit.MetersPerPixel} px from where the uGUI zone was, in the window's frame {root.InverseTransformVector(actual - expected) / UiKit.MetersPerPixel}; zone {zone}");
        // Above the zone the collider goes on, so a ray that grazes the zone's top edge does not leave the panel (seen on the headset).
        var above = bar.WorldPoint(new Vector2(zone.center.x, zone.y - TitleBarView.Above / 2));
        Assert.That(Physics.Raycast(from, above - from, out var aboveHit, 10f, ~0, QueryTriggerInteraction.Collide), Is.True);
        Assert.That(aboveHit.collider.GetComponentInParent<TitleBarView>(), Is.EqualTo(bar), "the room above the zone");
        foreach (var fx in new[] { 0.02f, 0.5f, 0.98f })
            foreach (var fy in new[] { 0.05f, 0.5f, 0.95f })
            {
                var target = bar.WorldPoint(new Vector2(zone.x + fx * zone.width, zone.y + fy * zone.height));
                Assert.That(Physics.Raycast(from, target - from, out var hit, 10f, ~0, QueryTriggerInteraction.Collide), Is.True);
                Assert.That(hit.collider.GetComponentInParent<TitleBarView>(), Is.EqualTo(bar),
                    $"the ray to ({fx}, {fy}) of the zone hit {hit.collider.name} of {hit.collider.transform.root.name}");
            }
    }

    [UnityTest]
    public IEnumerator TheTitleBar_FollowsARayThatPointsAtItsZone_WhateverTheInputEventsSay()
    {
        // On the headset UI Toolkit sent no pointer events for slow approaches from below, over the lower half of the zone (#276).
        yield return new WaitForSeconds(0.5f);
        var bar = Object.FindAnyObjectByType<ConversationCoordinator>().StatusWindow.TitleBar;
        yield return null;
        var zone = bar.ZoneBounds;
        var from = Camera.main.transform.position;
        Ray To(float x, float y) { var target = bar.WorldPoint(new Vector2(x, y)); return new Ray(from, target - from); }

        Assert.That(bar.PointsAtZone(To(zone.center.x, zone.yMax - 1)), Is.True, "the lower edge of the zone");
        Assert.That(bar.PointsAtZone(To(zone.center.x, zone.y + 1)), Is.True, "the upper edge of the zone");
        Assert.That(bar.PointsAtZone(To(zone.center.x, zone.yMax + 6)), Is.False, "below the zone");
        Assert.That(bar.PointsAtZone(To(zone.center.x, zone.y - 6)), Is.False, "above the zone");
    }

    [Test]
    public void TheRig_HasNoActiveTeleportInteractor()
    {
        // XRClaw runs in passthrough mixed reality without teleport locomotion (#240); an active Teleport Interactor draws a permanent curved red ray.
        foreach (var ray in Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            Assert.That(ray.gameObject.name, Does.Not.Contain("Teleport").IgnoreCase, ray.gameObject.name);
    }

    // The rig stands in the real room: a stick that turns or moves it takes Momo out of view (#366).
    [UnityTest]
    public IEnumerator TheThumbsticks_NeitherTurnNorMoveTheUser()
    {
        right = InputSystem.AddDevice<XRSimulatedController>();
        left = InputSystem.AddDevice<XRSimulatedController>();
        InputSystem.SetDeviceUsage(right, UnityEngine.InputSystem.CommonUsages.RightHand);
        InputSystem.SetDeviceUsage(left, UnityEngine.InputSystem.CommonUsages.LeftHand);
        yield return null;
        var camera = Camera.main.transform;
        var position = camera.position;
        var forward = camera.forward;

        foreach (var stick in new[] { Vector2.down, Vector2.right, Vector2.up })
        {
            InputSystem.QueueDeltaStateEvent(right.primary2DAxis, stick);
            InputSystem.QueueDeltaStateEvent(left.primary2DAxis, stick);
            yield return new WaitForSeconds(0.5f);
            InputSystem.QueueDeltaStateEvent(right.primary2DAxis, Vector2.zero);
            InputSystem.QueueDeltaStateEvent(left.primary2DAxis, Vector2.zero);
            yield return new WaitForSeconds(0.5f);

            Assert.That(Vector3.Angle(camera.forward, forward), Is.LessThan(1f), $"turned by {stick}");
            Assert.That(Vector3.Distance(camera.position, position), Is.LessThan(0.01f), $"moved by {stick}");
        }
    }

    [Test]
    public void TheEditorTestLevel_StartsNoXrProvider()
    {
        // The Standalone tab, which the Editor uses, loads no provider; the Android tab does.
        var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
        Assert.That(manager == null || manager.activeLoader == null);
        Assert.That(UnityEngine.XR.XRSettings.isDeviceActive, Is.False);
    }

    [Test]
    public void TheInteractionSimulator_IsTheEditorTestLevel_AndDrivesTheRigsCamera()
    {
        // XRScene starts it by itself (EditorInteractionSimulator); XRI's automatic start is off, for DesktopScene's sake.
        var simulator = XRInteractionSimulator.instance;
        Assert.That(simulator, Is.Not.Null);
        Assert.That(simulator.cameraTransform, Is.SameAs(Camera.main.transform));
    }

    // Passthrough (#114): the headset app draws the real room behind the scene, so the camera must leave the background
    // transparent and the AR components must ask the runtime for the camera image.

    [Test]
    public void ThePassthroughCamera_ClearsToTransparentBlack_ForTheRoomToShowThrough()
    {
        var camera = Camera.main;

        Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
        Assert.That(camera.backgroundColor, Is.EqualTo(new Color(0, 0, 0, 0)));
    }

    [Test]
    public void TheScene_HasAnARSession_AndTheRigsCameraAnARCameraManager()
    {
        Assert.That(Object.FindObjectsByType<ARSession>().Length, Is.EqualTo(1));
        Assert.That(Camera.main.GetComponent<ARCameraManager>(), Is.Not.Null);
    }

    [Test]
    public void TheRig_KeepsThePlacements_WithAnAnchorManager_AndLeavesTheEditorAlone()
    {
        var placements = Object.FindAnyObjectByType<RoomPlacements>(FindObjectsInactive.Include);
        Assert.That(placements, Is.Not.Null);
        Assert.That(placements.GetComponent<ARAnchorManager>(), Is.Not.Null);
        Assert.That(placements.enabled, Is.False, "the Editor has no anchors");
        Assert.That(Camera.main.cullingMask, Is.Not.Zero);
    }

    [Test]
    public void ThePassthroughCamera_HasNoPostProcessing()
    {
        // A camera without URP's additional data does no post-processing either.
        var data = Camera.main.GetComponent<UniversalAdditionalCameraData>();
        Assert.That(data == null || !data.renderPostProcessing);
    }

#if UNITY_EDITOR
    [Test]
    public void TheAndroidOpenXR_EnablesThePassthroughFeatures()
    {
        var android = OpenXRSettings.GetSettingsForBuildTargetGroup(UnityEditor.BuildTargetGroup.Android);

        Assert.That(android.GetFeature<MetaQuestFeature>().enabled, Is.True);
        Assert.That(android.GetFeature<ARSessionFeature>().enabled, Is.True);
        Assert.That(android.GetFeature<ARCameraFeature>().enabled, Is.True);
        // Looks read the CPU image of the camera, which the Meta feature must support (#293, ADR 0025).
        Assert.That(android.GetFeature<ARCameraFeature>().cameraImageSupportEnabled, Is.True);
        Assert.That(android.GetFeature<ARAnchorFeature>().enabled, Is.True, "the placements need the room's anchor (#289)");
        // The passthrough is a composition layer: without this feature the room stays black.
        Assert.That(android.GetFeature<UnityEngine.XR.OpenXR.Features.CompositionLayers.OpenXRCompositionLayersFeature>().enabled, Is.True);
    }

    [Test]
    public void TheAndroidUrpAsset_HasHdrOff()
    {
        // Passthrough needs HDR off.
        var asset = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset"));

        Assert.That(asset.FindProperty("m_SupportsHDR").boolValue, Is.False);
    }

    [Test]
    public void TheAndroidUrpRenderer_HasPostProcessingOff()
    {
        // Meta's graphics settings for the passthrough: post-processing off on the renderer too, not only on the camera.
        var renderer = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/Mobile_Renderer.asset");

        Assert.That(renderer.postProcessData, Is.Null);
    }

    [Test]
    public void TheUrpAssets_RenderAtScale1Point5_With4xMsaa()
    {
        var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        var pc = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");

        Assert.That(mobile.renderScale, Is.EqualTo(1.5f), "ADR 0020: sharp text");
        Assert.That(mobile.msaaSampleCount, Is.EqualTo(4));
        Assert.That(pc.renderScale, Is.EqualTo(1.5f));
        Assert.That(pc.msaaSampleCount, Is.EqualTo(4));
    }
#endif
}
