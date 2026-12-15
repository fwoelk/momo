using System;
using UnityEngine.UIElements;

/// <summary>Shared click and pointer wiring for UI Toolkit window views (#306).</summary>
public static class PanelWiring
{
    /// <summary>Calls <paramref name="action"/> when the element named <paramref name="name"/> under <paramref name="root"/> is clicked while <paramref name="enabled"/> holds; does nothing if the element is absent.</summary>
    public static void OnClick(VisualElement root, string name, Func<bool> enabled, Action action)
    {
        root.Q(name)?.RegisterCallback<ClickEvent>(_ =>
        {
            if (enabled())
                action();
        });
    }

    /// <summary>Forwards pointer enter and leave on <paramref name="element"/> with the pointer id.</summary>
    public static void TrackPointer(VisualElement element, Action<int> entered, Action<int> left)
    {
        element.RegisterCallback<PointerEnterEvent>(e => entered?.Invoke(e.pointerId));
        element.RegisterCallback<PointerLeaveEvent>(e => left?.Invoke(e.pointerId));
    }
}
