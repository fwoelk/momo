# What `Application.HasUserAuthorization(UserAuthorization.Microphone)` means

Background for issue #165 (check the microphone permission at startup in a desktop scene and a Quest 3S Android scene). In a live Unity 6000.5.6f1 macOS Editor session `HasUserAuthorization(Microphone)` returned False while macOS denied the Editor's microphone access. It was unknown whether that False means "denied" or "unsupported". This note collects what the Unity 6000.0 docs say. The 6000.5 pages were not read separately; the 6000.0 pages are the current docs.unity.com version selector entry "6000.0 LTS".

Unity's docs.unity3d.com URLs redirect (301) to docs.unity.com; the redirect targets are listed. Every page marked read in full was fetched as raw HTML and its body text (definition to remarks, examples) read in full. Only Unity's own docs were used; no Apple or Android pages were needed, none are linked from the relevant pages except Android's `Manifest.permission` list.

## Sources

All under https://docs.unity.com/en-us/engine/6000.0/ :

- `script-reference/unityengine/application/hasuserauthorization`, read in full. Summary line: "Check if the user has authorized use of the webcam or microphone on iOS and WebGL."
- `script-reference/unityengine/application/requestuserauthorization`, read in full.
- `script-reference/unityengine/userauthorization`, read in full.
- `script-reference/unityengine/microphone`, read in full.
- `script-reference/unityengine/microphone/start`, read in full.
- `script-reference/unityengine/android/permission`, read in full (struct overview).
- `script-reference/unityengine/android/permission/microphone`, read in full.
- `script-reference/unityengine/android/permission/hasuserauthorizedpermission`, read in full.
- `script-reference/unityengine/android/permission/requestuserpermission`, read in full.
- `manual/platform-specific/android/developing/device-features-and-permissions/permissions-in-unity`, read in full.
- `manual/platform-specific/android/developing/device-features-and-permissions/requesting-permissions`, read in part (first ~3500 characters: overview and the three-step flow; the rest, on `RequestUserPermissions` and callbacks, was not read).
- `manual/platform-specific/apple-mac/player-settings-mac-os`, searched, not read in full: the whole page was grepped for "microphone", "usage description", "entitle", "hardened", "audio input", "sandbox" and only the lines around the Usage Description entries were read.

Not found: any manual or script-reference page that describes `HasUserAuthorization` for macOS, Android, or the Editor beyond the sentences quoted below. No release notes were searched.

## 1. Which platforms support the API

- The one-line description names "iOS and WebGL" (`HasUserAuthorization`). `RequestUserAuthorization` is described as for "the webcam or microphone on iOS, and the webcam only on WebGL".
- `HasUserAuthorization` Remarks: "Explicit user consent to use features is only needed in WebGL. In other build targets, this function always returns true." This contradicts the description line (which says iOS) and the `RequestUserAuthorization` page (which has an iOS example with Info.plist keys). The docs do not resolve this.
- `UserAuthorization` and `Microphone` pages: "The Microphone API is not available for the Web platform" / "Microphone is not supported in the Unity Web player". So on WebGL only `WebCam` is meaningful; `Microphone` is not.
- macOS Editor, macOS standalone player, Android: not named in any of the three pages. By the Remarks sentence they fall under "other build targets". "Not stated in the docs" whether the Editor counts as a build target.
- Android has its own API (question 4); the `RequestUserAuthorization` page does not mention Android.

## 2. What True and False mean

- True: per the Remarks, "the result of a previous call to Application.RequestUserAuthorization" was a grant (return description for `bool` is empty in the docs). On other build targets it "always returns true".
- False: the docs never state what False means, and never define "denied", "not yet determined" or "unsupported". The `RequestUserAuthorization` example prints "webcam not found" / "Microphone not found" for False, which is the only hint, and it is not a definition.
- There is no way in this API to tell denied from not determined from unsupported: it returns a `bool` and no other state is documented. Not stated in the docs.
- The docs say the method "is used to check the result of a previous call to RequestUserAuthorization", so it is documented as meaningful only after that request completed. Whether it works without a prior request: not stated in the docs.
- Consequence for #165: the docs predict True everywhere except WebGL. The observed False in the macOS Editor with macOS denying the Editor therefore does not match the documented "always returns true" for non-WebGL targets. The docs do not explain this; the observation suggests that on macOS the call reflects the OS state, but that is an inference from one observation, not a documented fact.

## 3. macOS Editor and macOS player

- Editor: not stated in the docs whether `HasUserAuthorization` or `RequestUserAuthorization` work in the macOS Editor.
- macOS player: not stated in the docs whether they work.
- Declaring the microphone: the macOS Player Settings page lists "Microphone Usage Description" ("Enter the reason for accessing the microphone on the device.") and "Camera Usage Description", next to "Target minimum macOS Version". The page does not name the underlying key (`NSMicrophoneUsageDescription`) in the lines read; the lines containing "info.plist" on that page (about macOS Info.plist generally) were located but not read in context.
- Entitlements, hardened runtime and App Sandbox for the microphone: not searched beyond the grep above, which found no match for "entitle", "sandbox" or "audio input". Not stated in the page as read.
- `RequestUserAuthorization` example (iOS): "Make sure NSCameraUsageDescription and NSMicrophoneUsageDescription are in the Info.plist." That comment is iOS-specific.

## 4. Android

- `UnityEngine.Android.Permission` (struct, `UnityEngine.AndroidJNIModule`): `Permission.Microphone` is the constant `"android.permission.RECORD_AUDIO"`.
- `Permission.HasUserAuthorizedPermission(string)` returns bool "Whether the requested permission has been granted." Its microphone example only logs when True.
- `Permission.RequestUserPermission(string)` "doesn't wait for the user response and returns immediately. If the system permission dialog is displayed, the application suspends." Check the result afterwards with `HasUserAuthorizedPermission`. An overload takes `PermissionCallbacks`.
- A permission the Android App Manifest does not declare: "the device doesn't show the permission dialogue" (manual, permissions-in-unity).
- Runtime permissions need Target API Level at least 23 (manual, requesting-permissions).
- Does `Microphone.Start` trigger the request by itself? On Android, yes, per the manual: "If the application uses the Microphone class [Unity] adds the RECORD_AUDIO permission to the Android App Manifest and requests permission from the user the first time that the application uses Microphone." (sentence has a missing subject in the original). Adding `unityplayer.SkipPermissionsDialog` to the manifest stops these automatic requests, after which the app must request manually.
- Whether `Microphone.Start` triggers a request on iOS, macOS or the Editor: not stated in the docs. The `Microphone.Start` and `Microphone` pages contain no permission text at all.
- The docs do not link `HasUserAuthorization` to `Permission` anywhere; they are separate APIs for separate platforms (iOS/WebGL vs Android). On Android the `Application.HasUserAuthorization` remark ("always returns true") would make it useless as a check, so `Permission.HasUserAuthorizedPermission(Permission.Microphone)` is the documented Android check.

## 5. Silence when the permission is missing

- Not stated in the docs. `Microphone.Start` documents only: "The function returns null if the recording fails to start." The page says nothing about permissions, nor about returning a clip filled with silence. Whether a missing permission leads to null or to a silent clip: not stated in the docs.

## Open points for #165 (not answered by the docs)

- What `HasUserAuthorization(Microphone)` returns in the macOS Editor and in a built macOS player, and why it was False in the observed session.
- Whether False can be told apart from "not determined"; the API has no third state.
- Behaviour of `Microphone.Start` without permission on macOS and Quest (null versus silence). Only an experiment on the target devices can answer this.
