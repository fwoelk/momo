using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

/// <summary>
/// Makes the far ray of a controller precise while it points at an area of a window: the window of a website item (#214), the title bar of a
/// workspace item (#283). The far ray casts a cone, and the XR Interaction Toolkit prefers an interactable the cone touches to the panel the
/// ray points at: the page of a website item beside the buttons of its top bar, the grab handle beside the title bar's Pin. With a cone angle
/// of 0 the ray hits only what it really points at. It is decided for each controller on its own, so the other one can still grab. The
/// decision is geometric (where the ray meets the window), not a UI hit, so it has no gaps between the areas.
/// </summary>
public class WindowRayPrecision : MonoBehaviour
{
    const float RescanSeconds = 1f;
    /// <summary>How far around the window, in panel pixels, a ray still counts as pointing at it: the cone is off a little before the ray reaches the window.</summary>
    public const float MarginPixels = 24f;

    // The casters that are precise now, with their usual angle and the areas they point at: areas of several windows can share a caster.
    static readonly Dictionary<CurveInteractionCaster, (float angle, HashSet<WindowRayPrecision> areas)> precise =
        new Dictionary<CurveInteractionCaster, (float, HashSet<WindowRayPrecision>)>();

    Func<Ray, bool> pointsAt;
    float nextScan;
    NearFarInteractor[] interactors = new NearFarInteractor[0];

    /// <summary>
    /// Whether the ray from <paramref name="origin"/> along <paramref name="direction"/> meets the plane of <paramref name="window"/>, placed by its
    /// middle at world scale 1, inside its rectangle of <paramref name="sizePixels"/>, widened by <see cref="MarginPixels"/>. A ray that points
    /// away from the window or runs parallel to it does not.
    /// </summary>
    public static bool RayPointsAtWindow(Vector3 origin, Vector3 direction, Transform window, Vector2 sizePixels)
    {
        if (window == null)
            return false;
        var plane = new Plane(window.forward, window.position);
        var ray = new Ray(origin, direction);
        if (!plane.Raycast(ray, out var distance))
            return false;
        var local = (Vector2)window.InverseTransformPoint(ray.GetPoint(distance)) / UiKit.MetersPerPixel;
        var half = sizePixels / 2 + Vector2.one * MarginPixels;
        return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y;
    }

    /// <summary>Watches the rays for an area; <paramref name="pointsAt"/> says whether a ray points at it.</summary>
    public void Attach(Func<Ray, bool> pointsAt) => this.pointsAt = pointsAt;

    void Update()
    {
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + RescanSeconds;
            interactors = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Exclude);
        }
        foreach (var interactor in interactors)
        {
            if (interactor == null || !(interactor.farInteractionCaster is CurveInteractionCaster caster))
                continue;
            var origin = caster.effectiveCastOrigin;
            if (pointsAt(new Ray(origin.position, origin.forward)))
                MakePrecise(caster);
            else
                Release(caster);
        }
    }

    void OnDisable()
    {
        foreach (var caster in new List<CurveInteractionCaster>(precise.Keys))
            Release(caster);
    }

    void MakePrecise(CurveInteractionCaster caster)
    {
        if (!precise.TryGetValue(caster, out var state))
            precise[caster] = state = (caster.coneCastAngle, new HashSet<WindowRayPrecision>());
        state.areas.Add(this);
        caster.coneCastAngle = 0;
    }

    void Release(CurveInteractionCaster caster)
    {
        if (!precise.TryGetValue(caster, out var state) || !state.areas.Remove(this) || state.areas.Count > 0)
            return;
        precise.Remove(caster);
        if (caster != null)
            caster.coneCastAngle = state.angle;
    }
}
