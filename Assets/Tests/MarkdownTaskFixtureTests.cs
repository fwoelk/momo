using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The gateway plugin finds the task item that a click names by scanning the note's lines; the headset counts them from Markdig's tree (#342).
/// Both read <c>openclaw-plugin/test/fixtures/markdown-tasks.json</c>, so a note whose task items they count differently fails here or in the plugin's tests.
/// </summary>
[TestFixture]
public class MarkdownTaskFixtureTests
{
    static readonly string FixturePath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "openclaw-plugin", "test", "fixtures", "markdown-tasks.json"));

    static IEnumerable<TestCaseData> Cases() =>
        JArray.Parse(File.ReadAllText(FixturePath)).Select(c => new TestCaseData((string)c["markdown"], c["tasks"].Select(t => ((string)t[0], (bool)t[1])).ToArray()).SetName((string)c["name"]));

    [TestCaseSource(nameof(Cases))]
    public void TaskBoxes_InDocumentOrder_MatchTheFixture(string markdown, (string text, bool isChecked)[] expected)
    {
        var note = MarkdownRenderer.Build(markdown);

        var found = note.Query(className: MarkdownRenderer.TaskClass).ToList()
            .Select(box => (Regex.Replace(box.parent.Q<Label>().text, "<[^>]+>", ""), box.ClassListContains(MarkdownRenderer.TaskDoneClass))).ToArray();
        Assert.That(found, Is.EqualTo(expected));
    }
}
