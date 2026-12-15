# Microphone access and noise suppression on Meta Quest 3S (Horizon OS) from Unity

Question: how does an app get the microphone on Quest 3S from Unity, and is there automatic background noise suppression on the app's mic stream? Primary sources only (Unity, Meta, Android, Khronos). "Not stated" = no primary source read confirms it. Pages were fetched through a summarising fetch tool (Unity, Meta, Android pages) or as raw HTML (OpenXR spec, Android CDD), so quotes from the first group are as returned by that tool, not read in the browser. Date of reading: 2026-11-17.

Permission checking is already covered and not repeated here: see `unity-microphone-permission.md` (Unity `Permission`, `HasUserAuthorization`) and `platform-microphone-permissions.md` (Meta `RECORD_AUDIO` requirement, `OVRPermissionsRequester`).

## Sources

Unity (6000.0 docs):
- https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/microphone
- https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/microphone/start

Meta:
- https://developers.meta.com/vr/essentials/horizon-os-audio/ (Audio)
- https://developers.meta.com/vr/documentation/unity/ps-parties/ (Parties and Party Chat)
- https://developers.meta.com/vr/documentation/unity/voice-sdk-improving-results/ (Voice SDK Best Practices)
- https://developers.meta.com/horizon/design/audio-intro-devices/ (Listening devices)
- https://www.meta.com/quest/quest-3s/ (product page, specs section did not load)

Android:
- https://developer.android.com/reference/android/media/MediaRecorder.AudioSource
- https://developer.android.com/reference/android/media/audiofx/NoiseSuppressor
- https://developer.android.com/reference/android/media/audiofx/AcousticEchoCanceler
- https://developer.android.com/reference/android/media/audiofx/AutomaticGainControl
- Android Compatibility Definition Document 5.4 (android10-dev tag, read raw): https://android.googlesource.com/platform/compatibility/cdd/+/refs/heads/android10-dev/5_multimedia/5_4_audio-recording.md

Khronos:
- https://registry.khronos.org/OpenXR/specs/1.1/html/xrspec.html#XR_OCULUS_audio_device_guid (spec, raw HTML, full-text searched)
- https://registry.khronos.org/OpenXR/specs/1.1/man/html/XR_OCULUS_audio_device_guid.html

## 1. Unity side

- `Microphone` (UnityEngine.AudioModule): "Use this class to record to an AudioClip using a connected microphone." Members: `devices` ("A list of available microphone devices, identified by name."), `Start`, `End`, `IsRecording`, `GetPosition`, `GetDeviceCaps` ("Get the frequency capabilities of a device."). "Microphone is not supported in the Unity Web player."
- `Microphone.Start(string deviceName, bool loop, int lengthSec, int frequency)`: null or empty device name uses "the default microphone". `frequency` is "the sample rate of the AudioClip produced by the recording. Use AudioSettings.outputSampleRate so the recording matches the project's output sample rate." Supported range via `GetDeviceCaps`. Returns null "if the recording fails to start".
- What happens when the requested frequency is unsupported: not stated.
- Which Android audio source (`MIC`, `VOICE_RECOGNITION`, `VOICE_COMMUNICATION`, `UNPROCESSED`, `DEFAULT`) or which API (`AudioRecord`, OpenSL ES, AAudio) Unity's `Microphone` uses on Android: not stated on the pages read. Unity's engine source is closed and no Unity page names it. Whether Unity attaches `NoiseSuppressor`/`AEC`/`AGC`: not stated. The `Microphone` pages contain no text on noise suppression, echo cancellation or gain.
- Automatic RECORD_AUDIO request, `Permission.Microphone`: see `unity-microphone-permission.md`.
- Meta's Party Chat page tells Unity developers to use the Unity `Microphone` documentation to access the microphone ("In Unity, refer to the Unity Microphone documentation"), so Meta documents no Quest-specific Unity mic API.

## 2. Meta / Horizon OS side

- Permission: "Your app must request the `android.permission.RECORD_AUDIO` permission before accessing the microphone." Also "Communicate clearly to users when recording is active, using a visible indicator" (Audio page).
- Noise suppression and echo cancellation, the only statement found: for multiplayer voice chat, "use the platform's voice chat APIs to handle echo cancellation and noise suppression" (Audio page, Social apps). This tells apps to use the platform's voice chat path for NS/AEC. It does not say the platform applies NS to a plain Unity `Microphone` stream. Which "platform voice chat APIs" are meant is not named on the text returned; the Party Chat page is the Meta page on in-app versus party VoIP.
- Party Chat: "Android only allows one device to access the microphone at a time." Meta built Mic Switcher "to let users choose between Party VoIP and in-app VoIP." Suppressing in-app VoIP means "don't send the user's mic input to other users and don't play other users' audio to the user." The Mic Switcher sections "apply specifically to Android development." What processing Party Chat applies to the mic: not stated.
- Meta AI: "Horizon OS silences other apps' microphone input, including voice chat." while the assistant listens (Audio page). This is the only documented system-level mic interference found.
- Voice SDK Best Practices: for poor recognition, "Improve your microphone quality and reduce ambient noise in your room." No mention of NS settings, sample rate, or the Unity `Microphone` API. This implies, but does not state, that the Voice SDK does not remove noise for you.
- Mic hardware on Quest 3S (number of mics, array, beamforming, DSP): not stated on the Meta pages read. The Quest 3S product page loaded without a specs section. The "Listening devices" page has no Quest mic design text.
- Background mic capture while the app is not in focus: not stated ("background" does not appear in the Audio or Party Chat text returned).
- AEC, AGC, beamforming as Horizon OS features for apps: not stated by Meta in anything read. No Meta page found names an Android `AudioSource` that Horizon OS maps to NS.
- Unofficial, not a primary source: press coverage (mixed-news.com, androidcentral.com, as seen in search results only, not opened) reports that Meta shipped noise-cancelling and gain changes for the Quest 3 mic array in early 2024 (attributed to Mark Rabkin). That concerns Quest 3, not 3S, and I did not open the articles. A mictests.com user entry lists "Noise Suppression: Supported" for Quest 3; user-submitted, low confidence.

## 3. Android side

- `MediaRecorder.AudioSource`: "An audio source defines both a default physical source of audio signal, and a recording configuration."
  - `VOICE_COMMUNICATION`: "tuned for voice communications such as VoIP. It will for instance take advantage of echo cancellation or automatic gain control if available."
  - `VOICE_RECOGNITION`: "tuned for voice recognition." No processing statement on this page.
  - `UNPROCESSED`: "tuned for unprocessed (raw) sound if available, behaves like DEFAULT otherwise."
  - `MIC`: "Microphone audio source". `DEFAULT`: "Default audio source". `CAMCORDER`: "tuned for video recording". Neither text says what processing they apply.
- `NoiseSuppressor`: "an audio pre-processor which removes background noise from the captured signal." `isAvailable()`: "true if the device implements noise suppression". `create(int audioSession)` returns "null if the device does not implement noise suppression", attached via `AudioRecord.getAudioSessionId()`. Key sentence: "On some devices, NS can be inserted by default in the capture path by the platform according to the MediaRecorder.AudioSource used. The application should call NoiseSuppressor.getEnable() after creating the NS to check the default NS activation state on a particular AudioRecord session." `AcousticEchoCanceler` has the same default-insertion sentence (AEC page, via the saved fetch); `AutomaticGainControl` page was fetched but only the class description was read: "automatically normalizes the output of the captured signal by boosting or lowering input from the microphone".
- Android CDD 5.4.2 (android10-dev tag; I did not check the current release): devices declaring `android.hardware.microphone` MUST, by default, disable any noise reduction and any AGC when recording from `AudioSource.VOICE_RECOGNITION` [C-1-2, C-1-3]. AEC is only a SHOULD for `VOICE_COMMUNICATION`. Capture with `VOICE_COMMUNICATION` or `CAMCORDER` silences other apps' capture [C-1-3 in the concurrent capture section].
- Whether Horizon OS follows the CDD (it is not stated to be Android-certified): not stated in the sources read. The CDD binds certified Android devices; whether it applies to Quest is not documented by Meta in anything read.
- Android sets no rule that NS is on for plain `MIC` or `DEFAULT`; it only says some devices insert it per source.

## 4. OpenXR

- OpenXR 1.1 spec, section 12.199 `XR_OCULUS_audio_device_guid` (extension number 160, revision 1, not ratified, depends on OpenXR 1.0): "enables the querying of audio device information associated with an OpenXR instance." Functions `xrGetAudioOutputDeviceGuidOculus` and `xrGetAudioInputDeviceGuidOculus` fill a `wchar_t` buffer with a device GUID whose "format of this data matches the IMMDevice::GetId API". Rationale: "On Windows, there may be multiple audio devices available on the system." So it is a Windows (MMDevice) device-selection helper, not a capture API, and does not apply to Android on Quest. It carries no audio data and no processing flags.
- A full-text search of the OpenXR 1.1 spec HTML (with all registered extensions) found no occurrence of "microphone". The only other audio extension name is `XR_BD_spatial_audio_rendering` (output). So OpenXR defines no microphone or audio input capture API.

## Conclusion

- Documented mechanism: request `android.permission.RECORD_AUDIO`, call Unity `Microphone.Start`. Meta points Unity developers to the Unity `Microphone` docs and documents no Quest-specific capture API; OpenXR has none.
- Automatic noise suppression on Quest 3S, per primary sources: Meta does not document any. Meta's only statement is to use the platform voice chat APIs for NS/AEC, i.e. suppression is associated with voice chat, not promised for the raw app mic stream. Quest 3S mic hardware, any NS, and the audio source Unity uses on Android: not stated. Android says only that some devices insert NS by default depending on the audio source.
- What an app can do: (a) check on the device, since the docs cannot answer it: use `AudioRecord` through a Java/Kotlin plugin, call `NoiseSuppressor.isAvailable()`, create it on the session and read `getEnabled()` for the default state; (b) to try to get NS/AEC/AGC, use `VOICE_COMMUNICATION` (Android says it takes advantage of AEC/AGC "if available"; NS is not named there) and attach `NoiseSuppressor.create(...)` if `isAvailable()`; (c) to avoid processing, use `UNPROCESSED` (falls back to `DEFAULT`) or `VOICE_RECOGNITION` (CDD requires NS and AGC off by default, if Horizon OS follows the CDD, which is not stated); (d) otherwise do suppression in the app (own DSP/model) or via a Meta voice chat path. Caveat: `VOICE_COMMUNICATION` silences other apps' capture on Android (CDD), which could clash with Party Chat or Mic Switcher; Meta does not document that interaction on Quest.
- Unity's `Microphone` offers no way to choose the source or the effects (not stated on the pages); using a plugin is the route to control it.
