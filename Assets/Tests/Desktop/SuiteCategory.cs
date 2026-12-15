using NUnit.Framework;

// The suite of this assembly, for `tools/test-summary.py --run --suite desktop`.
[assembly: Category("desktop")]

// Fails the test that leaves a WorkspaceItem or an EventSystem behind (#308).
[assembly: UnityEngine.TestRunner.TestRunCallback(typeof(FailOnLeakedObjects))]
