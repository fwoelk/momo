using System.Linq;
using System.Collections;
using AgentMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Where Momo stands in XRScene and how the user changes it (#100, decision #82), driven in the Editor with the camera of the
/// rig moved by the test. The grab itself is forced through the interaction manager (unconditionally, as its update loop does): the simulator's hands are not driven here.
/// </summary>
public class XRMomoTests
{
    AgentMotionController motion;
    ConversationCoordinator view;

    // The agent does not open the conversation, and it does not reach the real gateway: without a gateway the opening would
    // fail and log an error, and with one the scene restores the stored workspace, website items included, whose Remote
    // Browser panel logs an error too. Nothing listens on port 9: every connection is refused, as on a laptop without services.
    static void CutOffTheGateway(Scene scene, LoadSceneMode mode)
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(ConversationCoordinator).GetField("openAtStart", flags)
            .SetValue(Object.FindAnyObjectByType<ConversationCoordinator>(), false);
        typeof(OpenClawClient).GetField("baseUrl", flags)
            .SetValue(Object.FindAnyObjectByType<OpenClawClient>(), "http://127.0.0.1:9");
    }

    [UnitySetUp]
    public IEnumerator LoadXRScene()
    {
        SceneManager.sceneLoaded += CutOffTheGateway;
        yield return SceneManager.LoadSceneAsync("XRScene");
        SceneManager.sceneLoaded -= CutOffTheGateway;
        yield return null;   // Start of the scene's components
        yield return null;   // the start pose is taken one frame later
        motion = Object.FindAnyObjectByType<AgentMotionController>();
        view = Object.FindAnyObjectByType<ConversationCoordinator>();
    }

    static Vector3 FovSpot(Transform camera)
    {
        var forward = Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;
        var spot = camera.position + Quaternion.Euler(0, 25, 0) * forward * 1.3f;
        return new Vector3(spot.x, camera.position.y, spot.z);
    }

    [Test]
    public void Momo_StartsInFixedMode_SnappedToTheFieldOfViewSpot_FacingTheUser()
    {
        var camera = Camera.main.transform;

        Assert.That(motion.CurrentMode, Is.EqualTo(MotionMode.Fixed));
        Assert.That(motion.transform.position, Is.EqualTo(FovSpot(camera)).Using(new Vector3EqualityComparer(0.01f)));
        var toUser = (camera.position - motion.transform.position).normalized;
        Assert.That(Vector3.Dot(motion.transform.forward, toUser), Is.GreaterThan(0.95f));
    }

    [Test]
    public void TheWindows_AreLockedToMomo_SoTheChatWindowIsOnTheUsersRight()
    {
        var chat = view.ChatWindow.Root;
        var settings = view.SettingsWindow.Root;

        // Momo's -X is the user's right (her +Z points at the user); the windows read from the user's side.
        Assert.That(Vector3.Dot(chat.position - motion.transform.position, -motion.transform.right), Is.GreaterThan(0.3f));
        Assert.That(Vector3.Dot(settings.position - motion.transform.position, motion.transform.right), Is.GreaterThan(0.3f));
        Assert.That(Vector3.Dot(chat.forward, -motion.transform.forward), Is.GreaterThan(0.99f));
        Assert.That(chat.right.y, Is.EqualTo(0).Within(1e-3f));
    }

    [UnityTest]
    public IEnumerator TheWindows_FollowMomo_InEveryMode()
    {
        var camera = Camera.main.transform;
        foreach (var mode in new[] { MotionMode.Fixed, MotionMode.Intelligent, MotionMode.RelativeToUser })   // not Relative first: it leaves her at the Intelligent spot
        {
            motion.SetMode(mode);
            var before = motion.transform.position;
            if (mode == MotionMode.Fixed)
            {
                // Her own place is where she stands: moved, and set again, so the controller keeps her there.
                motion.transform.position += new Vector3(0.5f, 0, 0.2f);
                motion.SetMode(mode);
            }
            else
            {
                // The controller moves her after the user: the user steps, and she is at her spot at once.
                // (Intelligent mode holds her destination until the user has gone far enough.)
                camera.position += new Vector3(-0.4f, 0, 0.3f);
                if (mode == MotionMode.Intelligent)
                    motion.SetMode(mode);   // takes the new pose of the user as the one to keep up with
                motion.SnapToTarget();
            }
            yield return null;

            Assert.That(Vector3.Distance(motion.transform.position, before), Is.GreaterThan(0.3f), mode + ": Momo moved");
            // The chat window is at her side, on the line through her right, as far as its offset says.
            var right = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(motion.transform.forward, Vector3.up).normalized);
            var expected = motion.transform.position - right * 0.55f;   // the lower edges align with the status window's
            Assert.That(view.ChatWindow.Root.position, Is.EqualTo(expected).Using(new Vector3EqualityComparer(0.01f)), mode.ToString());
        }
    }

    [Test]
    public void TheHandle_HangsBelowTheStatusWindow_BelowItsBottomEdgeByAGap()
    {
        var handle = motion.transform.Find("Handle");
        var bottomOfDisplay = -ConversationCoordinator.LowerEdgeOffset;

        Assert.That(handle.localPosition.y, Is.LessThan(bottomOfDisplay - view.StatusWindow.TitleBar.Height));
        Assert.That(handle.localPosition.y, Is.GreaterThan(bottomOfDisplay - view.StatusWindow.TitleBar.Height - 0.1f), "a gap, not far off");
        Assert.That(motion.GetComponent<XRGrabInteractable>().attachTransform, Is.SameAs(handle));
    }

    [Test]
    public void TheHandle_IsDrawnByTheRenderPipeline_NotByTheBuiltInStandardShader()
    {
        // The package's materials use the built-in Standard shader, which URP does not draw (magenta in the Editor, invisible
        // or magenta on the device): XR Claw's instance overrides them with URP materials, also those of the hidden pieces.
        var handle = motion.transform.Find("Handle");
        // The look of the handle is a UI Toolkit panel (#276), not one of the package's pieces.
        var renderers = handle.GetComponentsInChildren<Renderer>().Where(r => !r.transform.IsChildOf(handle.Find("Look")));

        Assert.That(renderers, Is.Not.Empty);
        foreach (var renderer in renderers)
        {
            Assert.That(renderer.sharedMaterial.shader.name, Does.StartWith("Universal Render Pipeline/"), renderer.name);
            // The overrides keep each part's own material: the grip the accent, the rest the base.
            Assert.That(renderer.sharedMaterial.name, Is.EqualTo(renderer.name == "Grip Accent" ? "Handle_Accent" : "Handle_Base"), renderer.name);
        }
    }

    [UnityTest]
    public IEnumerator TheHandle_ShowsAShortBarWithAWhiteDotAtItsLeft_AndKeepsItsGrabCollider()
    {
        var handle = motion.transform.Find("Handle");

        Assert.That(handle.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !r.transform.IsChildOf(handle.Find("Look"))), Is.Empty, "the prefab's pieces are hidden");
        var look = handle.Find("Look").GetComponent<UnityEngine.UIElements.UIDocument>();
        yield return null;   // the panel loads in the frame after it is made
        var bar = UnityEngine.UIElements.UQueryExtensions.Q(look.rootVisualElement, "Bar");
        var dot = UnityEngine.UIElements.UQueryExtensions.Q(look.rootVisualElement, "Dot");
        Assert.That(new[] { bar, dot }.Select(e => e.resolvedStyle.backgroundColor), Is.All.EqualTo(UiKit.Colors.Handle));
        Assert.That(new[] { bar, dot }.Select(e => e.pickingMode), Is.All.EqualTo(UnityEngine.UIElements.PickingMode.Ignore), "decorative");
        Assert.That(dot.layout.x, Is.LessThan(bar.layout.x), "the dot at the left of the bar, as the panel is drawn");
        Assert.That(Vector3.Dot(look.transform.forward, handle.forward), Is.LessThan(-0.99f), "read from its back, like the windows");
        var grab = handle.GetComponent<CapsuleCollider>();
        Assert.That(grab.enabled, Is.True);
        Assert.That(grab.bounds.size.y, Is.GreaterThan(2 * HandleLook.BarThickness * UiKit.MetersPerPixel), "the grab area is larger than the drawn bar");
        Assert.That(motion.GetComponent<XRGrabInteractable>().attachTransform, Is.SameAs(handle));
    }

    [UnityTest]
    public IEnumerator TheStatusWindow_TakesTheWindowsOrientation_SoItDoesNotTurnWithTheUsersHead()
    {
        motion.SetMode(MotionMode.Fixed);   // so she herself does not turn after the head
        var status = view.StatusWindow.Root;
        var before = status.rotation;

        Camera.main.transform.rotation = Quaternion.Euler(20, 100, 0);
        yield return null;

        Assert.That(status.rotation, Is.EqualTo(before).Using(new QuaternionEqualityComparer(1e-4f)));
        Assert.That(status.rotation, Is.EqualTo(view.ChatWindow.Root.rotation).Using(new QuaternionEqualityComparer(1e-4f)));
        var yawOnly = Vector3.ProjectOnPlane(motion.transform.forward, Vector3.up).normalized;
        Assert.That(Vector3.Dot(status.forward, -yawOnly), Is.GreaterThan(0.99f), "readable from Momo's front");
    }

    [UnityTest]
    public IEnumerator TheHandle_StaysBelowTheStatusWindow_WhenMomoIsPitched()
    {
        motion.SetMode(MotionMode.Fixed);
        motion.transform.rotation = Quaternion.Euler(40, motion.transform.eulerAngles.y, 0);
        motion.SetMode(MotionMode.Fixed);   // so the controller keeps the pitch instead of resetting it
        yield return null;

        Assert.That(motion.transform.forward.y, Is.LessThan(-0.5f), "Momo is pitched");
        var status = view.StatusWindow.Root;
        var handle = motion.transform.Find("Handle");
        var bottomOfDisplay = status.position.y;
        Assert.That(handle.position.x, Is.EqualTo(status.position.x).Within(1e-3f), "on the vertical line under the display");
        Assert.That(handle.position.z, Is.EqualTo(status.position.z).Within(1e-3f), "on the vertical line under the display");
        Assert.That(handle.position.y, Is.LessThan(bottomOfDisplay - view.StatusWindow.TitleBar.Height), "below the title bar's slot, not overlapping it");
        Assert.That(handle.position.y, Is.GreaterThan(bottomOfDisplay - view.StatusWindow.TitleBar.Height - 0.1f), "a gap, not far off");
    }

    [UnityTest]
    public IEnumerator TheHandle_DoesNotJump_WhenTheTitleBarsPillAppears()
    {
        var handle = motion.transform.Find("Handle");
        yield return null;
        var before = handle.position;

        var hover = view.StatusWindow.TitleBar.Hover;
        hover.Enter();
        hover.Advance(HoverProgress.Widen);
        yield return null;

        Assert.That(view.StatusWindow.TitleBar.Expanded, Is.True);
        Assert.That(handle.position, Is.EqualTo(before));
    }

    [Test]
    public void TheGeneralTabsMotionLabels_FollowTheMotionModes_ByNameAndOrder()
    {
        var modes = System.Enum.GetNames(typeof(MotionMode));

        Assert.That(GeneralTab.MotionModeLabels.Length, Is.EqualTo(modes.Length), "a label for every mode");
        for (var i = 0; i < modes.Length; i++)
            Assert.That(GeneralTab.MotionModeLabels[i].Replace(" ", ""), Is.EqualTo(modes[i]).IgnoreCase, "label " + i);
    }

    [UnityTest]
    public IEnumerator TheModeSwitcher_InTheSettingsWindow_ChangesMomosMode()
    {
        view.SettingsWindow.Open = true;
        yield return null;
        // The General tab is in the settings window's UI Toolkit panel (#278).
        var chips = view.SettingsWindow.View.Find("MotionOptions/Card");
        void Pick(string mode)
        {
            using var e = UnityEngine.UIElements.ClickEvent.GetPooled();
            var option = UnityEngine.UIElements.UQueryExtensions.Q(chips, mode);
            e.target = option;
            option.SendEvent(e);
        }

        Pick("Fixed");
        Assert.That(motion.CurrentMode, Is.EqualTo(MotionMode.Fixed));

        Pick("Relative to user");
        Assert.That(motion.CurrentMode, Is.EqualTo(MotionMode.RelativeToUser));

        Pick("Intelligent");
        Assert.That(motion.CurrentMode, Is.EqualTo(MotionMode.Intelligent));
    }

    // What a recentre does with her (#289).
    [UnityTest]
    public IEnumerator PlaceBesideUser_BringsMomoToTheStartSpot_AndKeepsHerMode()
    {
        var startPose = Object.FindAnyObjectByType<AgentStartPose>();
        foreach (var mode in new[] { MotionMode.Fixed, MotionMode.RelativeToUser, MotionMode.Intelligent })
        {
            motion.SetMode(mode);
            motion.transform.position += new Vector3(1, 0, 0);

            startPose.PlaceBesideUser();
            yield return null;
            yield return null;

            Assert.That(motion.CurrentMode, Is.EqualTo(mode));
            Assert.That(motion.transform.position, Is.EqualTo(FovSpot(Camera.main.transform)).Using(new Vector3EqualityComparer(0.01f)), mode.ToString());
        }
    }

    [UnityTest]
    public IEnumerator Fixed_KeepsMomoWhereSheIs_WhenTheUserWalksAway()
    {
        motion.SetMode(MotionMode.Fixed);
        var place = motion.transform.position;

        Camera.main.transform.position += new Vector3(0, 0, 3);
        yield return new WaitForSeconds(0.3f);

        Assert.That(motion.transform.position, Is.EqualTo(place).Using(Vector3EqualityComparer.Instance));
    }

    [UnityTest]
    public IEnumerator GrabAndRelease_KeepsIntelligent_AndMomoReturnsToTheFieldOfViewSpot_WithNoParkGesture()
    {
        var grab = motion.GetComponent<XRGrabInteractable>();
        // The rig's hands are inactive without a device or the simulator; a hand of the test grabs instead.
        var hand = new GameObject("Hand", typeof(SphereCollider));
        hand.GetComponent<SphereCollider>().isTrigger = true;
        var interactor = hand.AddComponent<XRDirectInteractor>();
        motion.SetMode(MotionMode.Intelligent);   // the headset starts Fixed; this one is about Intelligent
        var spot = motion.transform.position;
        var changes = 0;
        motion.OnModeChanged += _ => changes++;

        // The user drags her somewhere else and lets go.
        grab.interactionManager.SelectEnterUnconditionally((IXRSelectInteractor)interactor, grab);
        yield return null;
        Assert.That(motion.IsGrabbed, Is.True);
        motion.transform.position = spot + new Vector3(0.6f, 0, 0.2f);
        yield return null;
        grab.interactionManager.SelectExit((IXRSelectInteractor)interactor, grab);
        yield return null;

        Assert.That(motion.IsGrabbed, Is.False);
        Assert.That(motion.CurrentMode, Is.EqualTo(MotionMode.Intelligent));
        Assert.That(changes, Is.Zero, "no mode change, so nothing for a toast to announce");
        // She glides at her own speed per frame: wait until she is back, as long as the Editor's frame rate needs.
        var until = Time.realtimeSinceStartup + 10;
        while (Vector3.Distance(motion.transform.position, FovSpot(Camera.main.transform)) > 0.05f && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.That(motion.transform.position, Is.EqualTo(FovSpot(Camera.main.transform)).Using(new Vector3EqualityComparer(0.05f)));
    }
}
