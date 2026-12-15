using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Where the pixels of a world-space panel of fixed size mode are in space, for every pivot of its <see cref="UIDocument"/>.</summary>
public static class PanelPixels
{
    /// <summary>The point <paramref name="pixel"/> (panel pixels from the upper left corner) in meters from the panel's pivot, x right and y up.</summary>
    public static Vector2 LocalPoint(UIDocument document, Vector2 pixel)
    {
        var pivot = Vector2.Scale(PivotOf(document.pivot), document.worldSpaceSize);
        return new Vector2(pixel.x - pivot.x, pivot.y - pixel.y) * UiKit.MetersPerPixel;
    }

    /// <summary>The world position of the point <paramref name="pixel"/> (panel pixels from the upper left corner).</summary>
    public static Vector3 WorldPoint(UIDocument document, Vector2 pixel)
    {
        var local = LocalPoint(document, pixel);
        var panel = document.transform;
        return panel.position + panel.right * local.x + panel.up * local.y;
    }

    // The pivot as a fraction of the panel's size from its upper left corner.
    static Vector2 PivotOf(Pivot pivot) => pivot switch
    {
        Pivot.TopLeft => new Vector2(0, 0),
        Pivot.TopCenter => new Vector2(0.5f, 0),
        Pivot.TopRight => new Vector2(1, 0),
        Pivot.LeftCenter => new Vector2(0, 0.5f),
        Pivot.RightCenter => new Vector2(1, 0.5f),
        Pivot.BottomLeft => new Vector2(0, 1),
        Pivot.BottomCenter => new Vector2(0.5f, 1),
        Pivot.BottomRight => new Vector2(1, 1),
        _ => new Vector2(0.5f, 0.5f),
    };
}
