using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>
/// Windows that cross each other in space are each in front on their own side (<see cref="PanelDepth"/>): UI Toolkit panels write no
/// depth, so without it the window drawn last covers the other one whole.
/// </summary>
[TestFixture]
public class PanelDepthTests
{
    static readonly Vector3 Far = new Vector3(400, 60, 0);   // away from everything else in the scene

    WorkspaceItem left, right;
    Camera camera;
    RenderTexture texture;

    [TearDown]
    public void TearDown()
    {
        foreach (var item in new[] { left, right })
            if (item != null)
                Object.DestroyImmediate(item.gameObject);
        if (camera != null)
            Object.DestroyImmediate(camera.gameObject);
        if (texture != null)
            Object.DestroyImmediate(texture);
    }

    WorkspaceItem Spawn(string title, Vector3 position, float yaw, Color color)
    {
        var item = WorkspaceItem.Spawn(title, "", position, Quaternion.Euler(0, yaw, 0), "DOCUMENT");
        item.View.Bind();
        // Only the window card shows, in one color, so a pixel tells which window it is.
        foreach (var child in item.View.Root.Q(WorkspaceItemView.PanelName).Children())
        {
            if (child.ClassListContains(WorkspaceItemView.FrameClass))
                child.style.backgroundColor = color;
            else
                child.style.display = DisplayStyle.None;
        }
        item.TitleBar.gameObject.SetActive(false);
        return item;
    }

    [UnityTest]
    public IEnumerator TwoCrossingWindows_AreEachInFrontOnTheirOwnSide()
    {
        var center = Far + Vector3.forward * 1.6f;
        left = Spawn("left.txt", center + Vector3.left * 0.15f, -35, Color.red);
        right = Spawn("right.txt", center + Vector3.right * 0.15f, 35, Color.blue);
        camera = new GameObject("DepthCamera").AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(Far, Quaternion.identity);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.fieldOfView = 40;
        texture = new RenderTexture(256, 256, 24);
        camera.targetTexture = texture;
        for (var i = 0; i < 3; i++)
            yield return null;

        camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        RenderTexture.active = previous;

        // Where both windows are on a pixel's ray, the nearer one must show; pixels near the line where they cross are left out.
        int checkedPixels = 0, wrong = 0, leftInFront = 0, rightInFront = 0;
        for (var y = 0; y < texture.height; y += 4)
            for (var x = 0; x < texture.width; x += 4)
            {
                var ray = camera.ScreenPointToRay(new Vector3(x + 0.5f, y + 0.5f, 0));
                if (!Hit(left, ray, out var toLeft) || !Hit(right, ray, out var toRight) || Mathf.Abs(toLeft - toRight) < 0.02f)
                    continue;
                var pixel = image.GetPixel(x, y);
                var expectLeft = toLeft < toRight;
                checkedPixels++;
                if (expectLeft) leftInFront++; else rightInFront++;
                if ((pixel.r > pixel.b) != expectLeft)
                    wrong++;
            }
        Object.DestroyImmediate(image);

        Assert.That(leftInFront, Is.GreaterThan(20), "pixels where the left window is in front");
        Assert.That(rightInFront, Is.GreaterThan(20), "pixels where the right window is in front");
        Assert.That(wrong, Is.LessThanOrEqualTo(checkedPixels / 50), $"pixels showing the window behind, of {checkedPixels}");
    }

    // Where the ray meets the window's card, a little inside its edges (the corners are round), at what distance.
    static bool Hit(WorkspaceItem item, Ray ray, out float distance)
    {
        var view = item.View;
        if (!new Plane(-view.transform.forward, view.transform.position).Raycast(ray, out distance))
            return false;
        var p = ray.GetPoint(distance) - view.WorldPoint(view.Size / 2);
        var x = Vector3.Dot(p, view.transform.right) / UiKit.MetersPerPixel;
        var y = Vector3.Dot(p, view.transform.up) / UiKit.MetersPerPixel;
        return Mathf.Abs(x) < view.Size.x / 2 - 24 && Mathf.Abs(y) < view.Size.y / 2 - 24;
    }

    [UnityTest]
    public IEnumerator TheDepth_CoversExactlyTheWindowsCard()
    {
        left = Spawn("left.txt", Far, 20, Color.red);
        yield return null;
        yield return null;

        var depth = left.View.GetComponent<PanelDepth>();
        Assert.That(depth, Is.Not.Null);
        var quad = depth.Quad(0);
        Assert.That(quad.gameObject.activeInHierarchy, Is.True);
        var view = left.View;
        Assert.That(Vector3.Distance(quad.position, view.WorldPoint(view.Size / 2)), Is.LessThan(1e-4f));
        Assert.That(quad.lossyScale.x, Is.EqualTo(view.Size.x * UiKit.MetersPerPixel).Within(1e-4f));
        Assert.That(quad.lossyScale.y, Is.EqualTo(view.Size.y * UiKit.MetersPerPixel).Within(1e-4f));
    }

    [UnityTest]
    public IEnumerator AHiddenCard_WritesNoDepth()
    {
        left = Spawn("left.txt", Far, 0, Color.red);
        yield return null;
        left.View.Root.Q(className: WorkspaceItemView.FrameClass).style.display = DisplayStyle.None;
        yield return null;
        yield return null;

        Assert.That(left.View.GetComponent<PanelDepth>().Quad(0).gameObject.activeSelf, Is.False);
    }

    [TestCase("WorkspaceItem")]
    [TestCase("ChatWindow")]
    [TestCase("SettingsWindow")]
    [TestCase("StatusWindow")]
    [TestCase("ServiceRecoveryWindow")]
    [TestCase("StatusTitleBar")]
    [TestCase("ItemTitleBar")]
    [TestCase("HandleLook")]
    public void EveryPanelPrefab_HasADepth_WhoseCardsAreInItsTree(string prefab)
    {
        var depth = Resources.Load<GameObject>(prefab).GetComponentInChildren<PanelDepth>(true);
        Assert.That(depth, Is.Not.Null);
        Assert.That(depth.Cards, Is.Not.Empty);
        var trees = new List<VisualTreeAsset> { depth.GetComponent<UIDocument>().visualTreeAsset };
        if (depth.TryGetComponent<WorkspaceItemView>(out var item))
            trees.Add(item.WebsiteTree);
        foreach (var tree in trees)
            foreach (var card in depth.Cards)
                Assert.That(PanelDepth.Find(tree.CloneTree(), card), Is.Not.Null, $"{card} in {tree.name}");
    }
}
