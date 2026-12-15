using System;
using UnityEngine;

/// <summary>
/// The timing of the pill of a UI Toolkit title bar (#125, #276): <see cref="Hovered"/> stays
/// true for <see cref="Linger"/> seconds after the pointer left, so the pill does not flicker; <see cref="Progress"/> widens the
/// pill in <see cref="Widen"/> seconds. The pointer calls <see cref="Enter"/> and <see cref="Exit"/>; the owner calls
/// <see cref="Advance"/> every frame.
/// </summary>
public class HoverProgress
{
    public const float Linger = 0.3f;
    public const float Widen = 0.15f;

    bool inside;
    float sinceExit;

    /// <summary>Whether the pointer is over the bar, or left it less than <see cref="Linger"/> seconds ago.</summary>
    public bool Hovered { get; private set; }

    /// <summary>How far the pill is widened, from 0 (the line alone) to 1, linear in time.</summary>
    public float Progress { get; private set; }

    /// <summary>Called with <see cref="Progress"/> whenever it changes.</summary>
    public Action<float> ProgressChanged;

    public void Enter()
    {
        inside = true;
        Hovered = true;
    }

    public void Exit()
    {
        inside = false;
        sinceExit = 0;
    }

    /// <summary>Lets <paramref name="deltaTime"/> seconds pass; call every frame.</summary>
    public void Advance(float deltaTime)
    {
        if (Hovered && !inside)
        {
            sinceExit += deltaTime;
            Hovered = sinceExit < Linger;
        }
        var progress = Mathf.MoveTowards(Progress, Hovered ? 1 : 0, deltaTime / Widen);
        if (progress == Progress)
            return;
        Progress = progress;
        ProgressChanged?.Invoke(progress);
    }

    /// <summary>Collapses at once: a deactivated bar gets no exit event.</summary>
    public void Reset()
    {
        inside = false;
        Hovered = false;
        Advance(Widen);
    }
}
