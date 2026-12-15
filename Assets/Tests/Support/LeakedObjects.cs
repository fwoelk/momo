using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>
/// The objects a test must not leave behind: a <see cref="WorkspaceItem"/> or an <see cref="EventSystem"/> that
/// outlives the test breaks tests of other classes. Only what a test adds to the scenes that were open before it counts;
/// a scene the test loads brings its own EventSystem and goes with the test.
/// </summary>
public class LeakedObjects
{
    const string DontDestroyOnLoadScene = "DontDestroyOnLoad";

    readonly HashSet<EntityId> objectIds;
    readonly HashSet<SceneHandle> sceneHandles;

    LeakedObjects(HashSet<EntityId> objectIds, HashSet<SceneHandle> sceneHandles)
    {
        this.objectIds = objectIds;
        this.sceneHandles = sceneHandles;
    }

    public static LeakedObjects Baseline()
    {
        var scenes = new HashSet<SceneHandle>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
            scenes.Add(SceneManager.GetSceneAt(i).handle);
        return new LeakedObjects(new HashSet<EntityId>(Watched().Select(c => c.gameObject.GetEntityId())), scenes);
    }

    /// <summary>Names the watched objects added since the baseline, as "Type 'Name'". Destroy keeps an object until the
    /// end of the frame but disables its components at once, and Unity offers no direct "being destroyed" flag, so a
    /// disabled component in an active GameObject does not count.</summary>
    public List<string> Added()
    {
        return Watched()
            .Where(c => !IsDisabledInActiveObject(c) && !objectIds.Contains(c.gameObject.GetEntityId()) && InOpenScene(c.gameObject.scene))
            .Select(c => $"{c.GetType().Name} '{c.gameObject.name}'")
            .ToList();
    }

    bool InOpenScene(Scene scene) => scene.name == DontDestroyOnLoadScene || sceneHandles.Contains(scene.handle);

    static bool IsDisabledInActiveObject(Behaviour b) => b.gameObject.activeInHierarchy && !b.isActiveAndEnabled;

    static IEnumerable<Behaviour> Watched() =>
        Object.FindObjectsByType<WorkspaceItem>(FindObjectsInactive.Include).Cast<Behaviour>()
            .Concat(Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include));
}
