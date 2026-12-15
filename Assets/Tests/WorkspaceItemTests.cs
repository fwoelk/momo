using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

[TestFixture]
public class WorkspaceItemTests
{
    GameObject headObject;

    [SetUp]
    public void SetUp()
    {
        headObject = new GameObject("TestHead");
    }

    [TearDown]
    public void TearDown()
    {
        if (headObject != null)
            Object.DestroyImmediate(headObject);
    }

    [Test]
    public void CalculateLeftFlankPose_StandardForwardGaze_PositionsAtMinus25DegreesAnd1Point30Meters()
    {
        var headPos = new Vector3(0, 1.70f, 0);
        var headForward = Vector3.forward;

        var (position, rotation) = WorkspaceItem.CalculateLeftFlankPose(headPos, headForward);

        // Distance along gaze ray is 1.30m
        Assert.That(Vector3.Distance(position, headPos), Is.EqualTo(1.30f).Within(1e-4f));

        // Eye/chest level matches headPosition.y
        Assert.That(position.y, Is.EqualTo(headPos.y).Within(1e-4f));

        // Yaw offset is -25° (to the user's left, x < 0)
        float signedAngle = Vector3.SignedAngle(Vector3.forward, position - headPos, Vector3.up);
        Assert.That(signedAngle, Is.EqualTo(-25.0f).Within(1e-3f));
        Assert.That(position.x, Is.LessThan(0f));

        // Orientation is flat-facing the user, upright with pitch aligned to horizon
        var forward = rotation * Vector3.forward;
        Assert.That(forward.y, Is.EqualTo(0f).Within(1e-4f), "Pitch must be aligned to horizon");
        Assert.That(Vector3.Dot(forward, (position - headPos).normalized), Is.EqualTo(1.0f).Within(1e-4f), "Must face along gaze ray");
    }

    [Test]
    public void CalculateLeftFlankPose_TiltedGaze_ProjectsOnHorizontalPlanePreservingEyeLevel()
    {
        var headPos = new Vector3(1.5f, 1.65f, -2.0f);
        // User looking downward and slightly sideways
        var headForward = new Vector3(0.5f, -0.8f, 1.0f).normalized;

        var (position, rotation) = WorkspaceItem.CalculateLeftFlankPose(headPos, headForward);

        // Preserves head height
        Assert.That(position.y, Is.EqualTo(1.65f).Within(1e-4f));

        // Planar distance is 1.30m
        var planarOffset = new Vector3(position.x - headPos.x, 0, position.z - headPos.z);
        Assert.That(planarOffset.magnitude, Is.EqualTo(1.30f).Within(1e-4f));

        // Pitch is 0 (upright aligned to horizon)
        var itemForward = rotation * Vector3.forward;
        Assert.That(itemForward.y, Is.EqualTo(0f).Within(1e-4f));
    }

    [Test]
    public void CalculateLeftFlankPose_TransformOverload_MatchesVectorOverload()
    {
        headObject.transform.position = new Vector3(2.5f, 1.8f, -1.0f);
        headObject.transform.rotation = Quaternion.Euler(20f, 65f, 0f);

        var poseFromTransform = WorkspaceItem.CalculateLeftFlankPose(headObject.transform);
        var poseFromVectors = WorkspaceItem.CalculateLeftFlankPose(headObject.transform.position, headObject.transform.forward);

        Assert.That(poseFromTransform.position, Is.EqualTo(poseFromVectors.position));
        Assert.That(Quaternion.Angle(poseFromTransform.rotation, poseFromVectors.rotation), Is.EqualTo(0f).Within(1e-4f));
    }

    [Test]
    public void CalculateLeftFlankPose_NullTransform_DefaultsToOriginLookingForward()
    {
        var (pos, rot) = WorkspaceItem.CalculateLeftFlankPose((Transform)null);
        var (expectedPos, expectedRot) = WorkspaceItem.CalculateLeftFlankPose(Vector3.zero, Vector3.forward);

        Assert.That(pos, Is.EqualTo(expectedPos));
        Assert.That(Quaternion.Angle(rot, expectedRot), Is.EqualTo(0f).Within(1e-4f));
    }

    [Test]
    public void Spawn_SetsUpKinematicRigidbodyWithoutGravity()
    {
        var item = WorkspaceItem.Spawn("doc.txt", "content", Vector3.zero, Quaternion.identity);

        try
        {
            var rb = item.GetComponent<Rigidbody>();
            Assert.That(rb, Is.Not.Null, "Root must have Rigidbody");
            Assert.That(rb.isKinematic, Is.True, "Rigidbody must be kinematic");
            Assert.That(rb.useGravity, Is.False, "Gravity must be disabled");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task Spawn_BuildsTheWindowTitleBarAndHandle_InTheirLook()
    {
        var item = WorkspaceItem.Spawn("kernel.py", "def compute(): pass", Vector3.zero, Quaternion.identity);

        try
        {
            await Laid(item);
            var root = item.View.Root;

            // Outer card: UiKit.Colors.Surface with 20px rounded corners
            var frame = root.Q(className: WorkspaceItemView.FrameClass);
            Assert.That(frame, Is.Not.Null, "frame exists");
            Assert.That(frame.resolvedStyle.backgroundColor, Is.EqualTo(UiKit.Colors.Surface));
            Assert.That(frame.resolvedStyle.borderTopLeftRadius, Is.EqualTo(WorkspaceItem.OuterCornerRadius), "frame has 20px rounded corners");

            // Top accent header bar: UiKit.Colors.Accent with title
            var topBar = root.Q(className: WorkspaceItemView.TopBarClass);
            Assert.That(topBar, Is.Not.Null, "top bar exists");
            Assert.That(topBar.resolvedStyle.backgroundColor, Is.EqualTo(UiKit.Colors.Accent));
            Assert.That(LabelOf(item, WorkspaceItemView.TitleName).text, Is.EqualTo("kernel.py"));
            Assert.That(LabelOf(item, WorkspaceItemView.TitleName).resolvedStyle.color, Is.EqualTo(UiKit.Colors.AccentText));

            // Content container: UiKit.Colors.Card with high-contrast text
            var content = item.View.Find(WorkspaceItemView.ContentName);
            Assert.That(content, Is.Not.Null, "content card exists");
            Assert.That(content.resolvedStyle.backgroundColor, Is.EqualTo(UiKit.Colors.Card));
            Assert.That(LabelOf(item, WorkspaceItemView.BodyName).text, Is.EqualTo("def compute(): pass"));
            Assert.That(LabelOf(item, WorkspaceItemView.BodyName).resolvedStyle.color, Is.EqualTo(UiKit.Colors.Text));

            // The window is a world-space panel of the window's size, at world scale 1, placed by its middle
            Assert.That(item.View.Size, Is.EqualTo(WorkspaceItem.DefaultSize));
            Assert.That(item.transform.lossyScale, Is.EqualTo(Vector3.one));
            Assert.That(item.View.GetComponent<UIDocument>().panelSettings.renderMode, Is.EqualTo(PanelRenderMode.WorldSpace));

            // TitleBar mounted in 44px slot below window frame
            Assert.That(item.TitleBar, Is.Not.Null, "TitleBar exists");
            Assert.That(item.transform.Find("TitleBar"), Is.Not.Null, "TitleBar mounted on root");
            Assert.That(item.TitleBar.Height, Is.EqualTo(TitleBarView.Slot * UiKit.MetersPerPixel));
            Assert.That(TitleBarView.PanelOffset, Is.EqualTo(0.006f).Within(1e-6f));
            Assert.That(item.TitleBar.transform.localPosition.y, Is.EqualTo(-item.SizeMeters.y / 2 - 0.006f).Within(1e-5f), "6 mm below lower edge");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void Spawn_DefaultsToWorldPinnedState()
    {
        var item = WorkspaceItem.Spawn("doc.txt", "hello", Vector3.zero, Quaternion.identity);

        try
        {
            Assert.That(item.IsPinned, Is.True, "WorkspaceItem defaults to world-pinned state");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void Spawn_WithHeadTransform_PositionsAtLeftFlank()
    {
        headObject.transform.position = new Vector3(0, 1.75f, 0);
        headObject.transform.rotation = Quaternion.identity;

        var item = WorkspaceItem.Spawn("test.md", "notes", headObject.transform);

        try
        {
            var expectedPose = WorkspaceItem.CalculateLeftFlankPose(headObject.transform);
            Assert.That(item.transform.position, Is.EqualTo(expectedPose.position));
            Assert.That(Quaternion.Angle(item.transform.rotation, expectedPose.rotation), Is.EqualTo(0f).Within(1e-4f));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void SetSize_UpdatesWindowDimensions()
    {
        var item = WorkspaceItem.Spawn("sizes.txt", "testing sizes", Vector3.zero, Quaternion.identity);

        try
        {
            item.SetSize(WorkspaceItem.SizeSmall);
            Assert.That(item.View.Size, Is.EqualTo(WorkspaceItem.SizeSmall));
            Assert.That(item.SizeMeters, Is.EqualTo(WorkspaceItem.SizeSmall * UiKit.MetersPerPixel));
            Assert.That(item.SizeIndex, Is.EqualTo(0));

            item.SetSize(WorkspaceItem.SizeLarge);
            Assert.That(item.View.Size, Is.EqualTo(WorkspaceItem.SizeLarge));
            Assert.That(item.SizeIndex, Is.EqualTo(2));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task SetContent_UpdatesTitleAndBodyText()
    {
        var item = WorkspaceItem.Spawn("old_title.txt", "old content", Vector3.zero, Quaternion.identity);

        try
        {
            await Laid(item);
            item.SetContent("new_title.txt", "new content");
            Assert.That(item.Title, Is.EqualTo("new_title.txt"));
            Assert.That(item.Content, Is.EqualTo("new content"));
            Assert.That(LabelOf(item, WorkspaceItemView.TitleName).text, Is.EqualTo("new_title.txt"));
            Assert.That(LabelOf(item, WorkspaceItemView.BodyName).text, Is.EqualTo("new content"));

            var pillTitle = (Label)item.TitleBar.Find(TitleBarView.VersionName);
            Assert.That(pillTitle.text, Is.EqualTo("new_title.txt"), "TitleBar pill text must update with SetContent");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void Close_InvokesOnClosedCallback()
    {
        var item = WorkspaceItem.Spawn("closing.txt", "close me", Vector3.zero, Quaternion.identity);
        bool closedCalled = false;
        item.OnClosed += closedItem =>
        {
            if (closedItem == item)
                closedCalled = true;
        };

        try
        {
            item.Close();
            Assert.That(closedCalled, Is.True);
        }
        finally
        {
            if (item != null && item.gameObject != null)
                Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task TitleBar_SupportsResizePinAndCloseButtons()
    {
        var item = WorkspaceItem.Spawn("TestItem.py", "content", Vector3.zero, Quaternion.identity);
        bool closed = false;
        item.OnClosed += _ => closed = true;

        try
        {
            await Laid(item);
            var bar = item.TitleBar;
            Assert.That(bar.Find(TitleBarView.PillName), Is.Not.Null, "Pill exists");
            Assert.That(bar.Find(TitleBarView.ResizeName), Is.Not.Null, "Resize button exists");
            Assert.That(bar.Find(TitleBarView.PinName), Is.Not.Null, "Pin button exists");
            Assert.That(bar.Find(TitleBarView.CloseName), Is.Not.Null, "Close button exists");
            Assert.That(((Label)bar.Find(TitleBarView.VersionName)).text, Is.EqualTo("TestItem.py"));

            // Verify action invocation when expanded
            Expand(bar);

            TestUtil.Send<ClickEvent>(bar.Find(TitleBarView.ResizeName));
            Assert.That(item.CurrentWindowSize, Is.EqualTo(WorkspaceItem.WindowSize.Large), "Resize action invoked");

            TestUtil.Send<ClickEvent>(bar.Find(TitleBarView.PinName));
            Assert.That(item.IsPinned, Is.False, "Pin action invoked");

            TestUtil.Send<ClickEvent>(bar.Find(TitleBarView.CloseName));
            Assert.That(closed, Is.True, "Close action invoked");
        }
        finally
        {
            if (item != null)
                Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task TitleBar_PinTextureSwapsBetweenActiveAndInactive_WithTextTint()
    {
        var item = WorkspaceItem.Spawn("TestItem.py", "content", Vector3.zero, Quaternion.identity);
        try
        {
            await Laid(item);
            var icon = item.TitleBar.Find("PinIcon");

            // Unpinned -> PinInactiveIcon, with the unpinned hint
            item.TitleBar.Pinned = false;
            await Frames();
            Assert.That(icon.resolvedStyle.backgroundImage.texture.name, Is.EqualTo("PinInactiveIcon"));
            Assert.That(icon.resolvedStyle.unityBackgroundImageTintColor, Is.EqualTo(UiKit.Colors.Text), "Pin icon must be tinted with UiKit.Colors.Text (no blue)");

            // Pinned -> PinActiveIcon
            item.TitleBar.Pinned = true;
            await Frames();
            Assert.That(icon.resolvedStyle.backgroundImage.texture.name, Is.EqualTo("PinActiveIcon"));
            Assert.That(icon.resolvedStyle.unityBackgroundImageTintColor, Is.EqualTo(UiKit.Colors.Text), "Pin icon must be tinted with UiKit.Colors.Text (no blue)");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task SizeCycling_ResizesThePanel_AndReflowsTheElements()
    {
        var item = WorkspaceItem.Spawn("resize_cycle.txt", "line 1\nline 2\nline 3", Vector3.zero, Quaternion.identity);

        try
        {
            // Initial state: Medium (460x540)
            Assert.That(item.View.Size, Is.EqualTo(WorkspaceItem.SizeMedium));
            Assert.That(item.SizeIndex, Is.EqualTo(1));

            // Set to Small explicitly to test full cycle: Small -> Medium -> Large -> Small
            item.SetSize(WorkspaceItem.SizeSmall);
            await AssertContentCard(item, WorkspaceItem.SizeSmall, 0);

            item.CycleSize();
            await AssertContentCard(item, WorkspaceItem.SizeMedium, 1);

            item.CycleSize();
            await AssertContentCard(item, WorkspaceItem.SizeLarge, 2);

            item.CycleSize();
            await AssertContentCard(item, WorkspaceItem.SizeSmall, 0);
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    // The window has the size, and the content card lies 12 px inside it, 38 px below its top.
    static async Task AssertContentCard(WorkspaceItem item, Vector2 size, int index)
    {
        await Frames();
        Assert.That(item.View.Size, Is.EqualTo(size));
        Assert.That(item.SizeIndex, Is.EqualTo(index));
        var card = item.View.Bounds(WorkspaceItemView.ContentName);
        Assert.That(card.width, Is.EqualTo(size.x - 24).Within(1e-2f));
        Assert.That(card.height, Is.EqualTo(size.y - 50).Within(1e-2f));
    }

    [Test]
    public async Task WorkspaceItem_PinToggling_TogglesIsPinnedAndUpdatesIcon()
    {
        var item = WorkspaceItem.Spawn("pin_test.txt", "content", Vector3.zero, Quaternion.identity);

        try
        {
            await Laid(item);
            var pin = item.TitleBar.Find(TitleBarView.PinName);
            Assert.That(item.IsPinned, Is.True, "Starts pinned by default");
            Assert.That(pin.ClassListContains(TitleBarView.UnpinnedClass), Is.False, "Pinned shows PinActiveIcon");

            // Toggle to unpinned
            item.TogglePin();
            Assert.That(item.IsPinned, Is.False, "TogglePin flips to unpinned");
            Assert.That(pin.ClassListContains(TitleBarView.UnpinnedClass), Is.True, "Unpinned shows PinInactiveIcon");

            // Toggle back to pinned
            item.TogglePin();
            Assert.That(item.IsPinned, Is.True, "TogglePin flips back to pinned");
            Assert.That(pin.ClassListContains(TitleBarView.UnpinnedClass), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    // The pin button's hint says what a click does: unpin while pinned, pin while following.
    [Test]
    public async Task PinHint_SaysWhatAClickDoes()
    {
        var item = WorkspaceItem.Spawn("pin_hint.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            await Laid(item);
            Expand(item.TitleBar);
            var pin = item.TitleBar.Find(TitleBarView.PinName);

            TestUtil.PointAt(pin);
            Assert.That(item.TitleBar.Hint, Is.EqualTo(pin.tooltip));
            TestUtil.Send<PointerLeaveEvent>(pin);

            item.TogglePin();
            TestUtil.PointAt(pin);
            Assert.That(item.TitleBar.Hint, Is.EqualTo(((Label)item.TitleBar.Find(TitleBarView.PinName + "." + TitleBarView.UnpinnedState)).text));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task WorkspaceItem_CloseButton_IsInertWhileTitleBarAtRest()
    {
        var item = WorkspaceItem.Spawn("inert_test.txt", "content", Vector3.zero, Quaternion.identity);
        bool closedCalled = false;
        item.OnClosed += _ => closedCalled = true;

        try
        {
            await Laid(item);
            TestUtil.Send<ClickEvent>(item.TitleBar.Find(TitleBarView.CloseName));
            Assert.That(closedCalled, Is.False, "Close button must be inert while TitleBar is at rest");
        }
        finally
        {
            if (item != null && item.gameObject != null)
                Object.DestroyImmediate(item.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator WorkspaceItem_CloseButton_TriggersCleanupAndDestroysGameObject()
    {
        var item = WorkspaceItem.Spawn("closing_test.txt", "content", Vector3.zero, Quaternion.identity);
        bool closedCalled = false;
        item.OnClosed += closedItem =>
        {
            if (closedItem == item)
                closedCalled = true;
        };

        yield return new WaitUntil(() => item.TitleBar.Ready);
        Expand(item.TitleBar);
        TestUtil.Send<ClickEvent>(item.TitleBar.Find(TitleBarView.CloseName));

        Assert.That(closedCalled, Is.True, "OnClosed event fired");

        yield return null;
        Assert.That(item == null || item.gameObject == null, Is.True, "GameObject cleanly destroyed");
    }

    [Test]
    public async Task HandleLook_RendersDotAndBarWithExactDimensionsAndColor()
    {
        var item = WorkspaceItem.Spawn("handle.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            Assert.That(HandleLook.BarLength, Is.EqualTo(60f));
            Assert.That(HandleLook.BarThickness, Is.EqualTo(6f));
            Assert.That(HandleLook.DotSize, Is.EqualTo(12f));
            Assert.That(HandleLook.Gap, Is.EqualTo(8f));
            Assert.That(HandleLook.TotalWidth, Is.EqualTo(80f));

            await Frames();
            var look = item.Handle.GetComponentInChildren<UIDocument>().rootVisualElement;
            var dot = look.Q("Dot");
            var bar = look.Q("Bar");
            foreach (var (element, width, height) in new[] { (dot, 12f, 12f), (bar, 60f, 6f) })
            {
                Assert.That(element, Is.Not.Null);
                Assert.That(element.resolvedStyle.backgroundColor, Is.EqualTo(UiKit.Colors.Handle));
                Assert.That(element.pickingMode, Is.EqualTo(PickingMode.Ignore));
                Assert.That(element.layout.width, Is.EqualTo(width).Within(1e-2f));
                Assert.That(element.layout.height, Is.EqualTo(height).Within(1e-2f));
            }
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItem_GrabHandle_MountedWithExact0Point04MeterGapBelowTitleBarSlot()
    {
        var item = WorkspaceItem.Spawn("test.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            Assert.That(item.Handle, Is.Not.Null);
            Assert.That(item.Handle.name, Is.EqualTo("Handle"));
            Assert.That(item.Handle.localPosition.y, Is.EqualTo(ExpectedHandleY(item)).Within(1e-5f));
            Assert.That(item.Handle.GetComponentInChildren<UIDocument>(), Is.Not.Null, "the handle has the look of Momo's");

            // The handle follows the lower edge when the window is resized.
            item.SetWindowSize(WorkspaceItem.WindowSize.Large);
            Assert.That(item.Handle.localPosition.y, Is.EqualTo(ExpectedHandleY(item)).Within(1e-5f));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    // The handle's middle: the window's lower edge, the title bar slot, and 0.04 m below it.
    static float ExpectedHandleY(WorkspaceItem item) => -item.SizeMeters.y / 2 - TitleBarView.Slot * UiKit.MetersPerPixel - 0.04f;

    [Test]
    public async Task WorkspaceItem_GrabHandle_PositionUnchangedWhenTitleBarExpandsOnHover()
    {
        var item = WorkspaceItem.Spawn("test.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            await Laid(item);
            Assert.That(item.Handle.localPosition.y, Is.EqualTo(ExpectedHandleY(item)).Within(1e-5f));

            // Hover over title bar and expand it
            Expand(item.TitleBar);

            Assert.That(item.TitleBar.Expanded, Is.True);
            Assert.That(item.Handle.localPosition.y, Is.EqualTo(ExpectedHandleY(item)).Within(1e-5f),
                "Handle position must never change when TitleBar expands on hover");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    // A ray from the hand, held below and in front of the title bar, reaches each of its buttons before anything else of the item,
    // also Pin, the button nearest to the grab handle's collider.
    [Test]
    public async Task ARayFromBelow_ReachesEachTitleBarButton_BeforeTheHandle([Values(TitleBarView.ResizeName, TitleBarView.PinName, TitleBarView.CloseName)] string button)
    {
        var item = WorkspaceItem.Spawn("ray_test.txt", "content", new Vector3(0, 1.4f, 1), Quaternion.identity);
        try
        {
            await TestUtil.WaitUntil(() => item.View.Ready && item.TitleBar.Ready);
            item.TitleBar.Hover.Enter();
            item.TitleBar.Hover.Advance(HoverProgress.Widen);
            for (var frame = 0; frame < 3; frame++)
                await Awaitable.NextFrameAsync();
            Physics.SyncTransforms();

            var target = item.TitleBar.WorldPoint(item.TitleBar.Bounds(button).center);
            // The panels face away from their +Z: the user stands at -Z.
            foreach (var hand in new[] { new Vector3(0, -0.35f, -0.45f), new Vector3(0.15f, -0.45f, -0.35f), new Vector3(-0.1f, -0.25f, -0.5f) })
            {
                var origin = target + hand;
                var hits = Physics.RaycastAll(origin, (target - origin).normalized, 2f, ~0, QueryTriggerInteraction.Collide)
                    .Where(h => h.collider.transform.IsChildOf(item.transform)).OrderBy(h => h.distance).ToList();
                Assert.That(hits, Is.Not.Empty, $"{button} from {hand}");
                Assert.That(hits[0].collider.transform.IsChildOf(item.TitleBar.transform), Is.True, $"{button} from {hand}: first hit {hits[0].collider.name}");
            }
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    // The rays cast a cone, which takes the grab handle beside Pin before the panel the ray points at. A ray at the title bar is precise;
    // the other controller's ray is not touched, and can grab the handle meanwhile.
    [Test]
    public async Task ARayAtPin_HitsTheTitleBar_WhileTheOtherHandCanGrabTheHandle()
    {
        var item = WorkspaceItem.Spawn("cone_test.txt", "content", new Vector3(0, 1.4f, 1.3f), Quaternion.identity);
        var pointing = CreateRay("Pointing");
        var grabbing = CreateRay("Grabbing");
        try
        {
            await TestUtil.WaitUntil(() => item.View.Ready && item.TitleBar.Ready);
            item.TitleBar.Hover.Enter();
            item.TitleBar.Hover.Advance(HoverProgress.Widen);
            for (var frame = 0; frame < 3; frame++)
                await Awaitable.NextFrameAsync();
            var pin = item.TitleBar.WorldPoint(item.TitleBar.Bounds(TitleBarView.PinName).center);
            pointing.transform.position = new Vector3(0.2f, 1.1f, 0);
            pointing.transform.LookAt(pin);
            grabbing.transform.position = new Vector3(-0.2f, 1.1f, 0);
            grabbing.transform.LookAt(item.Handle);
            Physics.SyncTransforms();
            Assert.That(FirstHit(pointing, item), Is.SameAs(item.HandleCollider), "the cone takes the handle beside Pin");

            await TestUtil.WaitUntil(() => pointing.coneCastAngle == 0);
            Assert.That(FirstHit(pointing, item).transform.IsChildOf(item.TitleBar.transform), Is.True, "the precise ray hits the title bar");
            Assert.That(grabbing.coneCastAngle, Is.EqualTo(6));
            Assert.That(FirstHit(grabbing, item), Is.SameAs(item.HandleCollider), "the other hand");

            pointing.transform.LookAt(item.Handle);
            await TestUtil.WaitUntil(() => pointing.coneCastAngle == 6);
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
            Object.DestroyImmediate(pointing.gameObject);
            Object.DestroyImmediate(grabbing.gameObject);
        }
    }

    // A controller's far ray as the rig has it: a cone of 6 degrees. Without UI interaction, for which it would create an EventSystem.
    static CurveInteractionCaster CreateRay(string name)
    {
        var ray = new GameObject(name);
        ray.SetActive(false);
        var interactor = ray.AddComponent<NearFarInteractor>();
        interactor.enableUIInteraction = false;
        ray.SetActive(true);
        var caster = (CurveInteractionCaster)interactor.farInteractionCaster;
        caster.hitDetectionType = CurveInteractionCaster.HitDetectionType.ConeCast;
        caster.coneCastAngle = 6;
        return caster;
    }

    static Collider FirstHit(CurveInteractionCaster caster, WorkspaceItem item)
    {
        var targets = new List<Collider>();
        Assert.That(caster.TryGetColliderTargets(item.GrabInteractable.interactionManager, targets), Is.True, caster.name);
        return targets[0];
    }

    // The ray takes a collider the interaction manager maps to an interactable as that interactable: a panel's collider mapped to the
    // grab would turn a press on the title bar's Pin into a grab of the window, and the click would never reach the panel.
    [Test]
    public async Task OnlyTheHandlesCollider_BelongsToTheGrab_NotThePanelsColliders()
    {
        var item = WorkspaceItem.Spawn("grab_test.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            await TestUtil.WaitUntil(() => item.View.Ready && item.TitleBar.Ready);
            for (var frame = 0; frame < 3; frame++)
                await Awaitable.NextFrameAsync();

            var manager = item.GrabInteractable.interactionManager;
            var panels = item.GetComponentsInChildren<Collider>(true).Where(c => c != item.HandleCollider).ToList();
            Assert.That(panels, Is.Not.Empty, "the panels have colliders");
            foreach (var collider in panels)
                Assert.That(manager.TryGetInteractableForCollider(collider, out var owner) && ReferenceEquals(owner, item.GrabInteractable), Is.False, collider.name);
            Assert.That(manager.TryGetInteractableForCollider(item.HandleCollider, out var handleOwner) && ReferenceEquals(handleOwner, item.GrabInteractable), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItem_GrabPhysicsAndInteraction_RiggedKinematicWithoutGravity()
    {
        var item = WorkspaceItem.Spawn("physics_test.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            // Rigidbody on root
            var rb = item.GetComponent<Rigidbody>();
            Assert.That(rb, Is.Not.Null, "Root must have Rigidbody");
            Assert.That(rb.isKinematic, Is.True, "Rigidbody must be kinematic");
            Assert.That(rb.useGravity, Is.False, "Gravity must be disabled");

            // Handle Collider
            Assert.That(item.HandleCollider, Is.Not.Null, "Handle must have BoxCollider");
            Assert.That(item.HandleCollider.center, Is.EqualTo(Vector3.zero));

            // Verify effective world collider size is approximately 0.168m x 0.054m x 0.08m (ergonomic for grabbing)
            Vector3 worldSize = Vector3.Scale(item.HandleCollider.size, item.Handle.lossyScale);
            Assert.That(worldSize.x, Is.EqualTo(0.168f).Within(1e-4f));
            Assert.That(worldSize.y, Is.EqualTo(0.054f).Within(1e-4f));
            Assert.That(worldSize.z, Is.EqualTo(0.08f).Within(1e-4f));

            // XRGrabInteractable
            Assert.That(item.GrabInteractable, Is.Not.Null, "Root must have XRGrabInteractable");
            Assert.That(item.GrabInteractable.attachTransform, Is.EqualTo(item.Handle));
            Assert.That(item.GrabInteractable.movementType, Is.EqualTo(XRBaseInteractable.MovementType.Instantaneous));
            Assert.That(item.GrabInteractable.throwOnDetach, Is.False);
            Assert.That(item.GrabInteractable.forceGravityOnDetach, Is.False);
            Assert.That(item.GrabInteractable.colliders, Is.EqualTo(new[] { item.HandleCollider }), "grabbed by the handle only, not by the panels");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItem_SpawnLeftFlank_SpawnsItemWithHeadPoseOrCameraMain()
    {
        // With explicit camera
        var camGo = new GameObject("MainCamera", typeof(Camera));
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(1f, 1.8f, 2f);
        camGo.transform.rotation = Quaternion.Euler(0, 45f, 0);

        WorkspaceItem itemWithCam = null;
        WorkspaceItem itemWithoutCam = null;
        try
        {
            itemWithCam = WorkspaceItem.SpawnLeftFlank("with_cam.txt", "data");
            Assert.That(itemWithCam, Is.Not.Null);
            var expectedPose = WorkspaceItem.CalculateLeftFlankPose(camGo.transform);
            Assert.That(itemWithCam.transform.position, Is.EqualTo(expectedPose.position));
            Assert.That(Quaternion.Angle(itemWithCam.transform.rotation, expectedPose.rotation), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(itemWithCam.Handle, Is.Not.Null);
            Assert.That(itemWithCam.GrabInteractable, Is.Not.Null);
            Assert.That(itemWithCam.HandleCollider, Is.Not.Null);

            // Destroy camera and verify fallback
            Object.DestroyImmediate(camGo);
            camGo = null;

            itemWithoutCam = WorkspaceItem.SpawnLeftFlank("no_cam.txt", "fallback");
            Assert.That(itemWithoutCam, Is.Not.Null);
            var fallbackPose = WorkspaceItem.CalculateLeftFlankPose(Vector3.zero, Vector3.forward);
            Assert.That(itemWithoutCam.transform.position, Is.EqualTo(fallbackPose.position));
            Assert.That(Quaternion.Angle(itemWithoutCam.transform.rotation, fallbackPose.rotation), Is.EqualTo(0f).Within(1e-4f));
        }
        finally
        {
            if (camGo != null) Object.DestroyImmediate(camGo);
            if (itemWithCam != null) Object.DestroyImmediate(itemWithCam.gameObject);
            if (itemWithoutCam != null) Object.DestroyImmediate(itemWithoutCam.gameObject);
        }
    }

    [Test]
    public void WorkspaceItem_FollowBehavior_UpdatesPositionWhenHeadMovesWhileUnpinned_AndStaysStaticWhenPinned()
    {
        headObject.transform.position = new Vector3(0, 1.70f, 0);
        headObject.transform.rotation = Quaternion.identity;

        var item = WorkspaceItem.Spawn("follow_test.txt", "content", headObject.transform);
        item.FollowTarget = headObject.transform;
        try
        {
            var initialPos = item.transform.position;
            var initialRot = item.transform.rotation;
            Assert.That(item.IsPinned, Is.True, "Starts pinned by default");

            // 1. Move head while pinned -> item must stay static
            headObject.transform.position = new Vector3(1.5f, 1.70f, 2.0f);
            item.UpdateFollow();
            Assert.That(item.transform.position, Is.EqualTo(initialPos), "Position must remain static while pinned");
            Assert.That(item.transform.rotation, Is.EqualTo(initialRot), "Rotation must remain static while pinned");

            // 2. Unpin item -> captures relative pose to current head position
            item.IsPinned = false;
            Assert.That(item.IsPinned, Is.False);

            // Move head again -> item must follow head
            headObject.transform.position = new Vector3(2.5f, 1.80f, 3.0f);
            item.UpdateFollow();
            Assert.That(item.transform.position, Is.Not.EqualTo(initialPos), "Position must update when head moves while unpinned");
            Assert.That(item.transform.position.y, Is.EqualTo(1.80f).Within(1e-4f), "Eye level follows user height");

            // 3. Re-pin item -> becomes static again at new position
            item.IsPinned = true;
            var pinnedPos = item.transform.position;
            headObject.transform.position = new Vector3(5.0f, 1.70f, 0f);
            item.UpdateFollow();
            Assert.That(item.transform.position, Is.EqualTo(pinnedPos), "Position must stay locked after re-pinning");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void FollowingItem_KeepsItsPlaceBesideTheStatusWindow_NotTheHead()
    {
        var window = Object.Instantiate(Resources.Load<GameObject>("StatusWindow"), new Vector3(0, 1.2f, 1), Quaternion.identity);
        var item = WorkspaceItem.Spawn("follow_window.txt", "content", new Vector3(-1, 1.5f, 1), Quaternion.identity);
        try
        {
            item.TogglePin();

            headObject.transform.position = new Vector3(5, 1.7f, 5);
            item.UpdateFollow();
            Assert.That(Vector3.Distance(item.transform.position, new Vector3(-1, 1.5f, 1)), Is.LessThan(1e-4f), "the head moved, the status window did not");

            // Turned by 90 degrees to the right, what was on its left is behind it; a tilt does not count.
            window.transform.SetPositionAndRotation(new Vector3(2, 1.2f, 2), Quaternion.Euler(20, 90, 0));
            item.UpdateFollow();
            Assert.That(Vector3.Distance(item.transform.position, new Vector3(2, 1.5f, 3)), Is.LessThan(1e-4f), item.transform.position.ToString());
            Assert.That(Quaternion.Angle(item.transform.rotation, Quaternion.Euler(0, 90, 0)), Is.LessThan(0.1f));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
            Object.DestroyImmediate(window);
        }
    }

    [UnityTest]
    public IEnumerator FollowingItem_IsFixedToTheStatusWindow_InEveryFrameOfAMovement()
    {
        var window = Object.Instantiate(Resources.Load<GameObject>("StatusWindow"), new Vector3(0, 1.2f, 1), Quaternion.identity);
        var mover = window.AddComponent<MovesInLateUpdate>();
        var item = WorkspaceItem.Spawn("follow_moving.txt", "content", new Vector3(-1, 1.5f, 1), Quaternion.identity);
        try
        {
            item.TogglePin();
            mover.moving = true;
            for (var frame = 0; frame < 5; frame++)
            {
                yield return null;   // what the last frame showed
                var offset = window.transform.InverseTransformPoint(item.transform.position);
                Assert.That(Vector3.Distance(offset, new Vector3(-1, 0.3f, 0)), Is.LessThan(1e-3f), $"frame {frame}: {offset}");
                Assert.That(Quaternion.Angle(item.transform.rotation, window.transform.rotation), Is.LessThan(0.1f), $"frame {frame}");
            }
            Assert.That(window.transform.position.x, Is.GreaterThan(0.1f), "the window moved");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
            Object.DestroyImmediate(window);
        }
    }

    // Moves the status window when the conversation coordinator does.
    [DefaultExecutionOrder(200)]
    class MovesInLateUpdate : MonoBehaviour
    {
        public bool moving;

        void LateUpdate()
        {
            if (moving)
                transform.SetPositionAndRotation(transform.position + Vector3.right * 0.05f, transform.rotation * Quaternion.Euler(0, 5, 0));
        }
    }

    [Test]
    public void Follow_PutsTheItemAtTheSavedOffset()
    {
        var window = Object.Instantiate(Resources.Load<GameObject>("StatusWindow"), new Vector3(0, 1.2f, 1), Quaternion.Euler(0, 90, 0));
        var item = WorkspaceItem.Spawn("follow_saved.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            var offset = new Pose(new Vector3(-1, 0.3f, 0), Quaternion.Euler(0, 10, 0));
            item.Follow(offset);

            Assert.That(item.IsPinned, Is.False);
            Assert.That(item.TitleBar.Pinned, Is.False);
            Assert.That(Vector3.Distance(item.transform.position, new Vector3(0, 1.5f, 2)), Is.LessThan(1e-4f), item.transform.position.ToString());
            Assert.That(Quaternion.Angle(item.transform.rotation, Quaternion.Euler(0, 100, 0)), Is.LessThan(0.1f));
            Assert.That(item.FollowPose, Is.EqualTo(offset));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
            Object.DestroyImmediate(window);
        }
    }

    [Test]
    public void PlacementChanged_IsRaisedForTheUsersChanges_NotWhenAPlacementIsRestored()
    {
        var item = WorkspaceItem.Spawn("placement.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            var changes = 0;
            item.PlacementChanged += () => changes++;

            item.TogglePin();
            Assert.That(changes, Is.EqualTo(1), "unpinned");
            item.CycleSize();
            Assert.That(changes, Is.EqualTo(2), "resized");
            item.GrabInteractable.selectExited.Invoke(new UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs());
            Assert.That(changes, Is.EqualTo(3), "released");

            item.SetWindowSize(WorkspaceItem.WindowSize.Small);
            item.Follow(new Pose(Vector3.one, Quaternion.identity));
            Assert.That(changes, Is.EqualTo(3), "restored");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItem_Header_SupportsItemTypeAndFilename()
    {
        var item = WorkspaceItem.Spawn("script.py", "print('hello')", Vector3.zero, Quaternion.identity, "CODE");
        try
        {
            Assert.That(LabelOf(item, WorkspaceItemView.TitleName).text, Is.EqualTo("script.py"));
            Assert.That(LabelOf(item, WorkspaceItemView.TypeName).text, Is.EqualTo("CODE"));
            Assert.That(item.ItemType, Is.EqualTo("CODE"));

            item.SetType("PYTHON");
            Assert.That(LabelOf(item, WorkspaceItemView.TypeName).text, Is.EqualTo("PYTHON"));
            Assert.That(item.ItemType, Is.EqualTo("PYTHON"));

            item.SetContent("readme.md", "# Info", "DOC");
            Assert.That(LabelOf(item, WorkspaceItemView.TitleName).text, Is.EqualTo("readme.md"));
            Assert.That(LabelOf(item, WorkspaceItemView.TypeName).text, Is.EqualTo("DOC"));
            Assert.That(item.ItemType, Is.EqualTo("DOC"));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItem_WindowSizeEnum_CyclesCorrectly()
    {
        var item = WorkspaceItem.Spawn("enum_test.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            Assert.That(item.CurrentWindowSize, Is.EqualTo(WorkspaceItem.WindowSize.Medium));

            item.SetWindowSize(WorkspaceItem.WindowSize.Small);
            Assert.That(item.CurrentWindowSize, Is.EqualTo(WorkspaceItem.WindowSize.Small));
            Assert.That(item.View.Size, Is.EqualTo(WorkspaceItem.SizeSmall));

            item.SetWindowSize(WorkspaceItem.WindowSize.Large);
            Assert.That(item.CurrentWindowSize, Is.EqualTo(WorkspaceItem.WindowSize.Large));
            Assert.That(item.View.Size, Is.EqualTo(WorkspaceItem.SizeLarge));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItemRuntimeSupport_SpawnSample_SpawnsDocumentAtLeftFlank()
    {
        var item = WorkspaceItemRuntimeSupport.SpawnSample();
        try
        {
            Assert.That(item, Is.Not.Null);
            Assert.That(item.Title, Is.EqualTo("sample_document.md"));
            Assert.That(item.ItemType, Is.EqualTo("DOCUMENT"));
            Assert.That(LabelOf(item, WorkspaceItemView.TypeName).text, Is.EqualTo("DOCUMENT"));
            Assert.That(item.HandleCollider, Is.Not.Null);
            Assert.That(item.GrabInteractable, Is.Not.Null);
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public void WorkspaceItemRuntimeSupport_SecondaryButtonCheck_InitializesWithoutException()
    {
        var go = new GameObject("TestRuntimeSupport", typeof(WorkspaceItemRuntimeSupport));
        try
        {
            var support = go.GetComponent<WorkspaceItemRuntimeSupport>();
            Assert.That(support, Is.Not.Null);
            // Calling the edge check without connected physical devices should safely return false without throwing
            bool edge = support.CheckRightControllerSecondaryButtonEdge();
            Assert.That(edge, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void WorkspaceItemRuntimeSupport_TrySpawnSample_DebouncesRapidCalls()
    {
        var go = new GameObject("TestDebounceSupport", typeof(WorkspaceItemRuntimeSupport));
        try
        {
            var support = go.GetComponent<WorkspaceItemRuntimeSupport>();
            // First spawn succeeds
            bool first = support.TrySpawnSample();
            Assert.That(first, Is.True);

            // Immediate second spawn within cooldown is debounced (returns false, does not spawn duplicate)
            bool second = support.TrySpawnSample();
            Assert.That(second, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(go);
            // Clean up any spawned items from the test
            var spawned = Object.FindObjectsByType<WorkspaceItem>();
            foreach (var item in spawned)
            {
                Object.DestroyImmediate(item.gameObject);
            }
        }
    }

    // Auto-hide vertical scrollbar (#225)

    [Test]
    public async Task Scrollbar_ShortContentHidesScrollbar_LongContentShowsScrollbarAtTop()
    {
        var shortItem = WorkspaceItem.Spawn("Short", "Just one line.", Vector3.zero, Quaternion.identity);
        var longBody = string.Join("\n", System.Linq.Enumerable.Range(1, 60).Select(i => $"Line {i}: long note content for scrolling"));
        var longItem = WorkspaceItem.Spawn("Long", longBody, Vector3.zero, Quaternion.identity);

        try
        {
            await Laid(shortItem);
            await Laid(longItem);
            Assert.That(Scroll(shortItem), Is.Not.Null);
            Assert.That(ScrollerShown(shortItem), Is.False, "short content should hide scrollbar");

            Assert.That(ScrollerShown(longItem), Is.True, "overflowing content should show scrollbar");
            Assert.That(Scroll(longItem).scrollOffset.y, Is.EqualTo(0f).Within(1e-3f), "new item should start at top");
        }
        finally
        {
            Object.DestroyImmediate(shortItem.gameObject);
            Object.DestroyImmediate(longItem.gameObject);
        }
    }

    [Test]
    public async Task Scrollbar_UpdatesOnSetContentAndResize_AndPreservesScrollPositionOnInPlaceEdit()
    {
        var item = WorkspaceItem.Spawn("Note", "Short start.", Vector3.zero, Quaternion.identity);
        try
        {
            await Laid(item);
            Assert.That(ScrollerShown(item), Is.False);

            var longBody = string.Join("\n", System.Linq.Enumerable.Range(1, 60).Select(i => $"Line {i}: detailed workspace note text"));
            item.SetContent("Note", longBody);
            await Frames();
            Assert.That(ScrollerShown(item), Is.True, "growing content must show scrollbar");

            // Scroll partway down, then update content in place
            Scroll(item).scrollOffset = new Vector2(0f, 120f);
            item.SetContent("Note", longBody + "\nLine 61: appended");
            await Frames();
            Assert.That(Scroll(item).scrollOffset.y, Is.EqualTo(120f).Within(1f), "in-place content update must preserve scroll offset");

            // Scroll near the bottom, then shrink to a shorter-but-still-overflowing body: offset must clamp to new maxScroll
            Scroll(item).scrollOffset = new Vector2(0f, MaxScroll(item));
            var shorterOverflowingBody = string.Join("\n", Enumerable.Range(1, 35).Select(i => $"Line {i}: shorter overflowing note"));
            item.SetContent("Note", shorterOverflowingBody);
            await Frames();
            Assert.That(MaxScroll(item), Is.GreaterThan(0.5f), "35 lines must still overflow Medium viewport");
            Assert.That(ScrollerShown(item), Is.True);
            Assert.That(Scroll(item).scrollOffset.y, Is.EqualTo(MaxScroll(item)).Within(1f), "shrinking overflowing content must clamp scroll offset to new maxScroll");

            // Shrinking back to short text hides scrollbar and resets scroll to top
            item.SetContent("Note", "Short again.");
            await Frames();
            Assert.That(ScrollerShown(item), Is.False, "short content must hide scrollbar again");
            Assert.That(Scroll(item).scrollOffset.y, Is.EqualTo(0f).Within(1e-3f));

            // Medium-length content that fits in Large but overflows in Small
            var mediumBody = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Line {i}"));
            item.SetWindowSize(WorkspaceItem.WindowSize.Large);
            item.SetContent("Note", mediumBody);
            await Frames();
            Assert.That(ScrollerShown(item), Is.False, "30 lines should fit in Large window");

            item.SetWindowSize(WorkspaceItem.WindowSize.Small);
            await Frames();
            Assert.That(ScrollerShown(item), Is.True, "resizing to Small must show scrollbar");

            item.SetWindowSize(WorkspaceItem.WindowSize.Large);
            await Frames();
            Assert.That(ScrollerShown(item), Is.False, "resizing back to Large must hide scrollbar");
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    [Test]
    public async Task ScrollBy_AndGetScrollStateAsync_ScrollsViewportFractionsTopBottomAndReportsMetrics()
    {
        var longBody = string.Join("\n", Enumerable.Range(1, 200).Select(i => $"Line {i}: The quick brown fox jumps over the lazy dog."));
        var item = WorkspaceItem.Spawn("Note", "Short.", Vector3.zero, Quaternion.identity);
        item.SetManifestMetadata("note-1", "markdown", "note.md", 1);
        try
        {
            await Laid(item);

            var shortState = await item.GetScrollStateAsync();
            Assert.That(shortState.HasValue, Is.True);
            Assert.That(shortState.Value.Id, Is.EqualTo("note-1"));
            Assert.That(shortState.Value.Scrollable, Is.False);
            Assert.That(shortState.Value.AtTop, Is.True);
            Assert.That(shortState.Value.AtBottom, Is.True);
            Assert.That(shortState.Value.Progress, Is.EqualTo(0f).Within(1e-3f));

            item.SetContent("Note", longBody);
            await Frames();

            var topState = await item.GetScrollStateAsync();
            Assert.That(topState.Value.Scrollable, Is.True);
            Assert.That(topState.Value.AtTop, Is.True);
            Assert.That(topState.Value.AtBottom, Is.False);

            item.ScrollBy("down", 0.8f);
            await Frames();
            var afterDown = await item.GetScrollStateAsync();
            Assert.That(afterDown.Value.ScrollOffset, Is.EqualTo(0.8f * afterDown.Value.ViewportHeight).Within(2f));
            Assert.That(afterDown.Value.AtTop, Is.False);
            Assert.That(afterDown.Value.Progress, Is.GreaterThan(0f).And.LessThan(1f));

            item.ScrollBy("up", 0.4f);
            await Frames();
            var afterUp = await item.GetScrollStateAsync();
            Assert.That(afterUp.Value.ScrollOffset, Is.EqualTo(0.4f * afterUp.Value.ViewportHeight).Within(2f));

            item.ScrollBy("bottom");
            await Frames();
            var bottomState = await item.GetScrollStateAsync();
            Assert.That(bottomState.Value.AtBottom, Is.True);
            Assert.That(bottomState.Value.Progress, Is.EqualTo(1f).Within(1e-3f));

            item.ScrollBy("top");
            await Frames();
            var backTop = await item.GetScrollStateAsync();
            Assert.That(backTop.Value.AtTop, Is.True);
            Assert.That(backTop.Value.Progress, Is.EqualTo(0f).Within(1e-3f));
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }

    // The panels load their trees in the frame after they are made; the styles and the layout are there a frame later.
    static async Task Laid(WorkspaceItem item)
    {
        await TestUtil.WaitUntil(() => item.View.Ready && item.TitleBar.Ready);
        await Frames();
    }

    static async Task Frames(int count = 2)
    {
        for (var i = 0; i < count; i++)
            await Awaitable.NextFrameAsync();
    }

    static Label LabelOf(WorkspaceItem item, string name) => (Label)item.View.Find(name);

    static void Expand(TitleBarView bar)
    {
        bar.Hover.Enter();
        bar.Hover.Advance(HoverProgress.Widen);
    }

    static ScrollView Scroll(WorkspaceItem item) => (ScrollView)item.View.Find(WorkspaceItemView.ContentName);

    static bool ScrollerShown(WorkspaceItem item) => Scroll(item).verticalScroller.resolvedStyle.display == DisplayStyle.Flex
        && Scroll(item).verticalScroller.resolvedStyle.visibility == Visibility.Visible;

    static float MaxScroll(WorkspaceItem item) => Mathf.Max(0, Scroll(item).contentContainer.layout.height - Scroll(item).contentViewport.layout.height);

    // A pointer that enters the window or its title bar makes the item pointed at, until it leaves (WorkspaceSync, #220).
    [Test]
    public async Task Pointer_OverTheWindowOrTheTitleBar_MakesTheItemPointedAt()
    {
        var item = WorkspaceItem.Spawn("pointed.txt", "content", Vector3.zero, Quaternion.identity);
        try
        {
            await Laid(item);
            Assert.That(item.IsPointedAt, Is.False);

            TestUtil.Send<PointerEnterEvent>(item.View.Root.Q(className: WorkspaceItemView.FrameClass));
            Assert.That(item.IsPointedAt, Is.True, "the window");
            TestUtil.Send<PointerLeaveEvent>(item.View.Root.Q(className: WorkspaceItemView.FrameClass));
            Assert.That(item.IsPointedAt, Is.False);

            TestUtil.Send<PointerEnterEvent>(item.TitleBar.Zone);
            Assert.That(item.IsPointedAt, Is.True, "the title bar");
            TestUtil.Send<PointerLeaveEvent>(item.TitleBar.Zone);
            Assert.That(item.IsPointedAt, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(item.gameObject);
        }
    }
}
