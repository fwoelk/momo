using System.Collections.Generic;

/// <summary>
/// Provides the shared workspace summary and live user attention targets for the <c>cue:</c> line of user messages
/// (#220, #224, ADR 0021). <see cref="Pipeline"/> samples <see cref="PointingAt"/> and <see cref="LookingAt"/> while
/// each spoken utterance is active and latches targets that dwell continuously for at least
/// <see cref="Pipeline.AttentionDwellSeconds"/> (0.25 s) so brief sweeps are ignored while deliberate targets survive
/// lowering a hand or looking away before transcription finishes.
/// </summary>
public interface IWorkspaceCueSource
{
    /// <summary>Compact id/title list of currently open shared workspace items.</summary>
    IReadOnlyList<WorkspaceCueItem> OpenItems { get; }

    /// <summary>Manifest id of the workspace item currently targeted by ray or poke; null if none.</summary>
    string PointingAt { get; }

    /// <summary>Manifest id of the workspace item currently targeted by user gaze; null if none.</summary>
    string LookingAt { get; }
}
