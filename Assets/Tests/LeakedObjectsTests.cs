using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

[TestFixture]
public class LeakedObjectsTests
{
    GameObject added;
    Scene extraScene;

    [TearDown]
    public void TearDown()
    {
        if (added != null)
            Object.DestroyImmediate(added);
        if (extraScene.IsValid())
            SceneManager.UnloadSceneAsync(extraScene);
    }

    // What counts as left behind

    [Test]
    public void Added_AnEventSystemAddedAfterTheBaseline_IsNamed()
    {
        var baseline = LeakedObjects.Baseline();
        added = new GameObject("StrayEventSystem", typeof(EventSystem));

        Assert.That(baseline.Added(), Is.EqualTo(new[] { "EventSystem 'StrayEventSystem'" }));
    }

    [Test]
    public void Added_AWorkspaceItemAddedAfterTheBaseline_IsNamed()
    {
        var baseline = LeakedObjects.Baseline();
        added = new GameObject("StrayItem", typeof(WorkspaceItem));

        Assert.That(baseline.Added(), Is.EqualTo(new[] { "WorkspaceItem 'StrayItem'" }));
    }

    [Test]
    public void Added_AnObjectThatExistedAtTheBaseline_IsNotCounted()
    {
        added = new GameObject("OldEventSystem", typeof(EventSystem));
        var baseline = LeakedObjects.Baseline();

        Assert.That(baseline.Added(), Is.Empty);
    }

    // What does not count

    [Test]
    public void Added_AnObjectDestroyedImmediately_IsNotCounted()
    {
        var baseline = LeakedObjects.Baseline();
        added = new GameObject("GoneEventSystem", typeof(EventSystem));
        Object.DestroyImmediate(added);

        Assert.That(baseline.Added(), Is.Empty);
    }

    [Test]
    public void Added_AnObjectMarkedByDestroy_IsNotCounted()
    {
        var baseline = LeakedObjects.Baseline();
        added = new GameObject("DyingEventSystem", typeof(EventSystem));
        Object.Destroy(added);

        Assert.That(baseline.Added(), Is.Empty);
    }

    [Test]
    public void Added_AnObjectInASceneTheTestCreated_IsNotCounted()
    {
        var baseline = LeakedObjects.Baseline();
        extraScene = SceneManager.CreateScene("LeakedObjectsTestsScene");
        var inExtraScene = new GameObject("SceneEventSystem", typeof(EventSystem));
        SceneManager.MoveGameObjectToScene(inExtraScene, extraScene);

        Assert.That(baseline.Added(), Is.Empty);
    }

    [Test]
    public void Added_AnObjectInDontDestroyOnLoad_IsCounted()
    {
        var baseline = LeakedObjects.Baseline();
        added = new GameObject("PersistentEventSystem", typeof(EventSystem));
        Object.DontDestroyOnLoad(added);

        Assert.That(baseline.Added(), Is.EqualTo(new[] { "EventSystem 'PersistentEventSystem'" }));
    }
}
