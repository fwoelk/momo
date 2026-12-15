using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using UnityEngine.TestRunner;

/// <summary>Fails the test that leaves a <see cref="WorkspaceItem"/> or an EventSystem behind, naming the object. Set on
/// each test assembly with <c>[assembly: TestRunCallback(typeof(FailOnLeakedObjects))]</c>. Without it only the full suite
/// shows the fault, under the name of another test. It runs after the test's TearDown, which a test action does not.</summary>
public class FailOnLeakedObjects : ITestRunCallback
{
    LeakedObjects before;

    public void RunStarted(ITest testsToRun) { }

    public void RunFinished(ITestResult testResults) { }

    public void TestStarted(ITest test)
    {
        if (!test.IsSuite)
            before = LeakedObjects.Baseline();
    }

    public void TestFinished(ITestResult result)
    {
        if (result.Test.IsSuite || before == null)
            return;
        var leaked = before.Added();
        if (leaked.Count > 0 && result.ResultState.Status == TestStatus.Passed && result is TestResult testResult)
            testResult.SetResult(ResultState.Failure, $"The test left objects behind: {string.Join(", ", leaked)}");
    }
}
