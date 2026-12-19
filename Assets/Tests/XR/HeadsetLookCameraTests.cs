using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.ARFoundation;

// Looks after the headset slept (#432): the AR camera is started again on resume.
public class HeadsetLookCameraTests
{
    GameObject rig;

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(rig);

    ARCameraManager CreateManager()
    {
        rig = new GameObject("rig", typeof(Camera));
        return rig.AddComponent<ARCameraManager>();
    }

    [UnityTest]
    public IEnumerator RestartingTheCamera_SwitchesItOffForAFrame_ThenOnAgain()
    {
        var manager = CreateManager();
        var restart = new HeadsetLookCamera(manager).RestartAsync();
        Assert.That(manager.enabled, Is.False, "off until the next frame, so the subsystem stops and starts");
        while (!restart.GetAwaiter().IsCompleted)
            yield return null;
        Assert.That(manager.enabled, Is.True);
    }

    [UnityTest]
    public IEnumerator RestartingTheCamera_LeavesADisabledCameraOff()
    {
        var manager = CreateManager();
        manager.enabled = false;
        var restart = new HeadsetLookCamera(manager).RestartAsync();
        yield return null;
        Assert.That(restart.GetAwaiter().IsCompleted, Is.True);
        Assert.That(manager.enabled, Is.False, "the Camera setting that switched it off stays");
    }
}
