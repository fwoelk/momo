using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// Takes a look on the headset (#293, ADR 0025): the latest CPU image of the <see cref="ARCameraManager"/>, converted at
/// half size and mirrored horizontally (the left camera looks outward, so the picture reads like the user's view), then
/// encoded as a JPEG on the main thread. <see cref="LookTaker"/> gets it through a delegate, so it has no camera itself
/// and the Editor and laptop build none. A permission granted after the AR camera has started takes effect at the next
/// app start; until then, and without an image, a look has no picture. The headset closes the camera while it sleeps and
/// does not open it again by itself, so the app starts the camera again on resume (<see cref="RestartAsync"/>, #432).
/// </summary>
public sealed class HeadsetLookCamera
{
    /// <summary>JPEG quality of a look; about 105 KB at half size.</summary>
    public const int JpegQuality = 80;

    readonly ARCameraManager manager;

    /// <param name="manager">The rig's camera manager.</param>
    public HeadsetLookCamera(ARCameraManager manager) => this.manager = manager;

    /// <summary>
    /// The JPEG of the latest image at half size, or null if the camera has no permission or no image yet. Runs on the
    /// main thread: the conversion and the JPEG encoding need it.
    /// </summary>
    public Awaitable<byte[]> TakeLookAsync()
    {
        var result = new AwaitableCompletionSource<byte[]>();
        result.SetResult(Take());
        return result.Awaitable;
    }

    /// <summary>
    /// Starts the AR camera again: switched off for a frame, then on. The subsystem opens the camera when it starts,
    /// which is what a camera closed by the headset's sleep needs (#432).
    /// </summary>
    public async Awaitable RestartAsync()
    {
        if (manager == null || !manager.enabled)
            return;
        manager.enabled = false;
        await Awaitable.NextFrameAsync();
        if (manager != null)
            manager.enabled = true;
    }

    byte[] Take()
    {
        if (manager == null || !HasPermission())
            return null;
        if (!manager.TryAcquireLatestCpuImage(out var image))
            return null;
        using (image)
        {
            // 1728 x 1728 on the Quest 3S becomes 864 x 864.
            var parameters = new XRCpuImage.ConversionParams(image, TextureFormat.RGB24, XRCpuImage.Transformation.MirrorX)
            {
                outputDimensions = new Vector2Int(image.width / 2, image.height / 2),
            };
            using var buffer = new NativeArray<byte>(image.GetConvertedDataSize(parameters), Allocator.Temp);
            image.Convert(parameters, buffer);
            var texture = new Texture2D(parameters.outputDimensions.x, parameters.outputDimensions.y, parameters.outputFormat, false);
            try
            {
                texture.LoadRawTextureData(buffer);
                texture.Apply();
                return texture.EncodeToJPG(JpegQuality);
            }
            finally
            {
                UnityEngine.Object.Destroy(texture);
            }
        }
    }

    static bool HasPermission()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return UnityEngine.Android.Permission.HasUserAuthorizedPermission(HeadsetPermissions.CameraPermission);
#else
        return false;
#endif
    }
}
