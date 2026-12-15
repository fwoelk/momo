# Research note: Apple, Meta and Android sources

Second part of the research step for issue #165.

Sources limited to Apple, Meta Horizon, Android developer docs. Unity docs not consulted (out of scope). "not stated" = no primary source confirms it. Note: Apple pages were read via developer.apple.com/tutorials/data/documentation/....json (the HTML is JS-rendered); text is the page's own.

## 1. macOS

### Reading the status without a prompt

- `AVCaptureDevice.authorizationStatus(for:)` (`+authorizationStatusForMediaType:`) "Returns an authorization status that indicates whether the user grants the app permission to capture media". Supported types: `.video`, `.audio`. https://developer.apple.com/documentation/avfoundation/avcapturedevice/authorizationstatus(for:)
- Only `requestAccess(for:completionHandler:)` prompts: "If it returns notDetermined, call requestAccess(for:) to prompt the user". Docs describe the status call as a check; that it never prompts is implied, no explicit "does not prompt" sentence: not stated verbatim.
- States: `notDetermined`, `restricted`, `denied`, `authorized` (enum AVAuthorizationStatus). The pages read confirm `notDetermined` and the call semantics; the textual meaning of `restricted` vs `denied` (parental controls/MDM vs user refusal): not stated on the pages read.
- Important: "If a user has denied your app recording permission, or hasn't yet responded to the permission prompt, audio recordings contain only silence" (same authorizationStatus page). So with notDetermined/denied the mic delivers silence, not an error.
- The system remembers the choice and does not prompt again; user can change it in Settings (same page; and https://developer.apple.com/documentation/avfoundation/requesting-authorization-to-capture-and-save-media ).

### Requirements for a built player

- `NSMicrophoneUsageDescription` in Info.plist (same "requesting authorization" article).
- macOS entitlement `com.apple.security.device.audio-input` enabled in Signing & Capabilities (same article). Entitlement page: "whether the app may record audio using the built-in microphone and access audio input using Core Audio"; to add: enable Hardened Runtime capability, then Resource Access > Audio Input. macOS 10.7+. https://developer.apple.com/documentation/bundleresources/entitlements/com.apple.security.device.audio-input
- Hard rule (Important box): "Your app needs to contain the appropriate key in its Info.plist file, and the appropriate entitlement enabled in macOS, before it requests authorization or attempts to use a capture device. Otherwise, the system terminates your app."
  - Does this apply to merely reading authorizationStatus? Not stated. The sentence names "requests authorization or attempts to use a capture device"; reading the status is neither. Needs an empirical test.
- Sandbox requirement: whether the player must be sandboxed: not stated (the entitlement page only ties the entitlement to Hardened Runtime; the article calls it "sandbox-related" only in the fetch summary, not in Apple's text). Treat as not stated.
- Whether an unsigned / non-hardened Unity player needs the entitlement at all: not stated.

### Terminal / Unity Editor ("responsible process")

- Apple's pages read say nothing about TCC attribution to a "responsible process" (Terminal.app, Unity Hub, Editor) for child processes: not stated. Also not stated: which process's status `authorizationStatus` reports in that case. Must be tested empirically (Editor started from Hub/Terminal vs. built player double-clicked).

## 2. Quest (Horizon OS)

- Meta Audio page: "Your app must request the android.permission.RECORD_AUDIO permission before accessing the microphone." It does not describe the dialog, the flow, or denial behavior. https://developers.meta.com/vr/essentials/horizon-os-audio/
- Meta Voice SDK troubleshooting (Unreal page): "When the app launches on Meta Quest, the user is prompted to grant microphone access"; "If the user declines, voice features remain inactive"; re-enable via "the Meta Quest system settings under the app's permissions". So a system prompt exists on Quest and a settings entry (source is Voice SDK/Unreal; generalization to Unity apps is an inference). https://developers.meta.com/vr/documentation/unreal/vsdk-troubleshooting/
- RECORD_AUDIO is in Meta's "review-requiring" permission list (VOIP/microphone use), not prohibited (seen via search snippet; page itself not opened). https://developers.meta.com/vr/resources/permissions-review-required/
- Unity adds RECORD_AUDIO to the manifest when code touches `Microphone`, even if never called (search snippet from Meta "Remove permissions from your manifest"; page not opened). https://developers.meta.com/vr/resources/permissions-remove/
- `OVRPermissionsRequester`: has `Permission.RecordAudio` / `RecordAudioPermission` ("required for audio based Face Tracking capability"), `IsPermissionGranted` ("Returns whether the permission has been granted"; always true on non-Android), `Request`. Meta: "use Unity's Android Permission API directly to request permissions which require callbacks"; startup-toggle callbacks may miss due to a race condition. https://developers.meta.com/horizon/reference/unity/v74/class_o_v_r_permissions_requester/
  - So `OVRPermissionsRequester.IsPermissionGranted(Permission.RecordAudio)` is a documented non-prompting check on Quest.
- Meta tech note: Android plugins use `checkSelfPermission` / `requestPermissions` ("will show an android popup"); mentions microphone as common permission. https://developers.meta.com/horizon/blog/tech-note-android-plugins-and-permissions/
- `adb install -g` on Quest: not stated by Meta in anything read. Android docs: "To grant all runtime permissions automatically when you install an app on an emulator or test device, use the -g option" (`adb shell install -g PATH_TO_APK_FILE`); whether Horizon OS honors it: not stated. https://developer.android.com/training/permissions/requesting
- Missing permission: `Microphone.Start` returns null vs silence: not stated by Meta (and Unity docs not consulted). Android/Apple analogues: Apple documents silence (above). Android behavior for AudioRecord without permission: not checked.

## 3. Android

- `ContextCompat.checkSelfPermission()` "returns either PERMISSION_GRANTED or PERMISSION_DENIED, depending on whether your app has the permission." Two values only, so it does NOT distinguish never-asked from denied. https://developer.android.com/training/permissions/requesting
- Distinguishing: `shouldShowRequestPermissionRationale()` is documented as "Gets whether you should show UI with rationale before requesting a permission" (ActivityCompat reference); the training page says to call it when checkSelfPermission returns DENIED and "If this method returns true, show an educational UI". Return value for never-asked: not stated in the text read (false in both never-asked and permanently-denied cases per common knowledge; not confirmed from primary text here). So it cannot cleanly separate never-asked from permanent denial either. https://developer.android.com/reference/androidx/core/app/ActivityCompat
- Permanent denial: "if the user taps Deny ... more than once ... the user will no longer see the system permissions dialog". Debug-only: `adb shell dumpsys package PKG` shows flags `USER_SET` (denied once) and `USER_FIXED` (denied permanently); no app-side API stated for reading these flags. https://developer.android.com/training/permissions/requesting
- Android 11+: mic dialog offers "Only this time"; one-time permission is revoked later and the process terminated (same page). Permission can also be auto-denied/granted: "Each time your app needs to access functionality that requires a permission, check".
- `Permission.HasUserAuthorizedPermission` (Unity): not consulted; presumably wraps checkSelfPermission, not stated in primary sources here.

## Implications for #165 (inference, not source claims)

- Quest/Android: a startup check yields only granted / not-granted; "never asked" is not separable. Option: persist own "already asked" flag.
- macOS: native `authorizationStatus(.audio)` gives the 4-state answer; verify empirically that it does not terminate the app without the Info.plist key/entitlement and which process it reports for under Editor/Terminal.
