# Oculus Lipsync and alternatives for the agent's mouth

Question: is Oculus Lipsync still state of the art, would it fit XR Claw, and what are the alternatives? Date of reading: 2026-11-19. The findings come from web search summaries, not from pages read in full. Meta's claims are quoted as the search tool returned them; the alternatives come mostly from secondary roundups. Check the primary page before building on any single claim.

## Sources

Meta:
- https://developers.meta.com/vr/documentation/unity/audio-ovrlipsync-unity/ (Unity)
- https://developers.meta.com/vr/documentation/unreal/audio-ovrlipsync/ (Unreal, names the replacement)
- https://communityforums.atmeta.com/t5/Unity-Development/META-XR-ALL-IN-ONE-Ovr-lip-sync-missing/td-p/1260994 (forum report, not Meta)

Alternatives (secondary):
- https://github.com/Gamekozo/uLipSync
- https://talking-avatar.dev/alternatives/10-best-open-source-lip-sync-alternatives-2026
- https://convai.com/blog/lip-syncing-virtual-ai-characters-techniques-integration-and-future-trends
- https://mocaponline.com/blogs/mocap-news/lip-sync-animation-guide

## Is Oculus Lipsync still state of the art?

No.

- Meta's Unity page marks it end-of-life: no support beyond v47, "strongly discourage its use", and the page is subject to removal.
- A forum user reports the OVR Lip Sync component is missing after moving to the Meta XR UPM packages (v69). This is a user report, not an official statement.
- Meta's Unreal page names the Movement SDK as the successor. Its audio-based face tracking gives the same 15 visemes through the `XR_META_face_tracking_visemes` OpenXR extension. Not confirmed for Unity.

## Fit for XR Claw

Poor. The agent is a 2D parametric smiley: `SmileyFaces.cs` has `mouth_open`, `mouth_round` and `mouth_width`, no blendshapes. Speech is server-side TTS played through an `AudioSource` in `AgentVoice`. Lipsync's 15 visemes would need a hand-made mapping onto those three parameters, on top of a closed-source, unmaintained native plugin that has to keep working on Unity 6000.6 and Quest.

## Alternatives

| Option | Fit |
|---|---|
| Amplitude to `mouth_open` | Likely enough for a smiley. `AudioSource.GetOutputData`, smoothed level, no dependency. |
| uLipSync (MIT) | The most-cited free OVRLipSync replacement. MFCC with Burst and Jobs, runtime only. Vowels could drive `mouth_round` and `mouth_width`. |
| SALSA LipSync Suite (paid) | Established, supports 2D sprites. Overkill. |
| TTS-side phoneme timing | Exact and free on the client, if the TTS server can return it. Not checked for the Qwen TTS server. Azure's current viseme output was not confirmed either. |
| NVIDIA Audio2Face | Targets 52 ARKit blendshapes, needs a GPU, adds latency. Does not fit. |
| Meta Movement SDK audio-to-face | Only if the project moves to a 3D avatar on Quest. |

## Recommendation

1. Start with amplitude-driven `mouth_open`.
2. If it looks too flat, add uLipSync and map vowels to `mouth_round` and `mouth_width`.
3. Check whether the TTS server can return phoneme timing; if so, prefer it.
