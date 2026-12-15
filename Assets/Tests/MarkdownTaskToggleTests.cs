using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Clicking a task item of a markdown note toggles it on the headset and on the gateway (#342), tested through <see cref="WorkspaceSync"/> and its items with a fake gateway client.</summary>
[TestFixture]
public class MarkdownTaskToggleTests
{
    const string Note = "- [ ] first\n- [x] second\n";
    FakeAgentSession session;
    ToggleHttpClient http;
    WorkspaceSync sync;
    WorkspaceItem item;

    [TearDown]
    public void TearDown()
    {
        sync?.Dispose();
        sync = null;
        foreach (var leftover in Object.FindObjectsByType<WorkspaceItem>())
            Object.DestroyImmediate(leftover.gameObject);
    }

    // the click and the request

    [Test]
    public async Task Click_FlipsTheBoxAtOnce_AndAsksTheGatewayWithIndexCheckedAndRevision()
    {
        await Open(Note);
        http.Gate = new TaskCompletionSource<TaskToggleResult>();

        Click(Boxes()[0]);

        Assert.That(IsChecked(Boxes()[0]), Is.True, "the box flips before the gateway has answered");
        await TestUtil.WaitUntil(() => http.Toggles.Count == 1);
        Assert.That(http.Toggles.Single(), Is.EqualTo(("notes", 0, true, 1)));
        http.Gate.SetResult(TaskToggleResult.Ok(2));
    }

    [Test]
    public async Task Ok_AdoptsTheNewRevision_WithoutFetchingTheNoteAgain()
    {
        await Open(Note);
        var contentRequests = http.ContentRequests;

        Click(Boxes()[1]);
        await TestUtil.WaitUntil(() => item.Revision == 2);

        Assert.That(IsChecked(Boxes()[1]), Is.False);
        Assert.That(http.Toggles.Single(), Is.EqualTo(("notes", 1, false, 1)));
        Assert.That(http.ContentRequests, Is.EqualTo(contentRequests));
        Assert.That(item.View.Notice, Is.Null.Or.Empty);
    }

    [Test]
    public async Task ASecondClick_WhileTheFirstIsInFlight_IsIgnored()
    {
        await Open(Note);
        http.Gate = new TaskCompletionSource<TaskToggleResult>();

        Click(Boxes()[0]);
        Click(Boxes()[1]);
        await Awaitable.NextFrameAsync();

        Assert.That(http.Toggles.Count, Is.EqualTo(1));
        Assert.That(IsChecked(Boxes()[1]), Is.True, "the second box stays as it was");
        http.Gate.SetResult(TaskToggleResult.Ok(2));
        await TestUtil.WaitUntil(() => item.Revision == 2);

        Click(Boxes()[1]);
        await TestUtil.WaitUntil(() => http.Toggles.Count == 2);
        Assert.That(http.Toggles[1], Is.EqualTo(("notes", 1, false, 2)), "the next click is sent with the new revision");
    }

    // refusals

    [Test]
    public async Task Failed_PutsTheBoxBack_AndShowsTheError()
    {
        await Open(Note);
        http.Reply = TaskToggleResult.Failed("gateway unreachable");

        Click(Boxes()[0]);
        await TestUtil.WaitUntil(() => !string.IsNullOrEmpty(item.View.Notice));

        Assert.That(IsChecked(Boxes()[0]), Is.False);
        Assert.That(item.View.Notice, Is.EqualTo(WorkspaceItem.TaskFailedNotice + "gateway unreachable"));
        Assert.That(item.Revision, Is.EqualTo(1));
    }

    [Test]
    public async Task Outdated_PutsTheBoxBack_SaysTheNoteWasOutdated_AndReloadsIt()
    {
        await Open(Note);
        http.Reply = TaskToggleResult.Outdated();
        http.Entry = new WorkspaceManifestEntry("notes", "Notes", "markdown", "notes.md", 2);
        http.Content = "- [x] first\n- [x] second\n- [ ] third\n";

        Click(Boxes()[0]);
        await TestUtil.WaitUntil(() => item.Revision == 2);
        await Awaitable.NextFrameAsync();

        Assert.That(item.Content, Is.EqualTo(http.Content));
        Assert.That(Boxes().Count, Is.EqualTo(3));
        Assert.That(item.View.Notice, Is.EqualTo(WorkspaceItem.TaskOutdatedNotice));
    }

    // where a click lands

    [Test]
    public async Task Click_OnTheTaskText_Toggles()
    {
        await Open(Note);

        Click(Boxes()[0].parent.Q<Label>());

        await TestUtil.WaitUntil(() => http.Toggles.Count == 1);
        Assert.That(http.Toggles.Single(), Is.EqualTo(("notes", 0, true, 1)));
        Assert.That(IsChecked(Boxes()[0]), Is.True);
    }

    [Test]
    public async Task Click_OnANestedPlainItem_DoesNotToggleTheTaskAboveIt()
    {
        await Open("- [ ] parent\n  - nested\n");

        Click(item.View.Find(WorkspaceItemView.MarkdownName).Query<Label>().ToList().Single(l => l.text == "nested"));
        await Awaitable.NextFrameAsync();

        Assert.That(http.Toggles, Is.Empty);
        Assert.That(IsChecked(Boxes()[0]), Is.False);
    }

    // the note after a click

    [Test]
    public async Task Ok_KeepsTheTickInTheNote_SoARebuildOfTheViewShowsIt()
    {
        await Open(Note);

        Click(Boxes()[0]);
        await TestUtil.WaitUntil(() => item.Revision == 2);

        Assert.That(item.Content, Is.EqualTo("- [x] first\n- [x] second\n"));
        var rebuilt = MarkdownRenderer.Build(item.Content).Query(className: MarkdownRenderer.TaskClass).ToList();
        Assert.That(rebuilt.Select(IsChecked), Is.EqualTo(new[] { true, true }));
    }

    [Test]
    public async Task Ok_WithAnUnknownRevision_ReloadsTheNote()
    {
        await Open(Note);
        http.Reply = TaskToggleResult.Ok(TaskToggleResult.UnknownRevision);
        http.Entry = new WorkspaceManifestEntry("notes", "Notes", "markdown", "notes.md", 2);
        http.Content = "- [x] first\n- [x] second\n- [ ] third\n";

        Click(Boxes()[0]);
        await TestUtil.WaitUntil(() => item.Revision == 2);
        await Awaitable.NextFrameAsync();

        Assert.That(item.Content, Is.EqualTo(http.Content));
        Assert.That(item.View.Notice, Is.Null.Or.Empty, "the file was written, so there is nothing to apologise for");
    }

    [Test]
    public async Task Failed_AfterTheNoteWasRebuilt_PutsBackTheBoxOfTheNoteThatIsShown()
    {
        await Open(Note);
        http.Gate = new TaskCompletionSource<TaskToggleResult>();

        Click(Boxes()[0]);
        item.SetContent("Notes", "- [x] first\n- [x] second\n");
        await Awaitable.NextFrameAsync();
        Assert.That(IsChecked(Boxes()[0]), Is.True);
        http.Gate.SetResult(TaskToggleResult.Failed("gateway unreachable"));
        await TestUtil.WaitUntil(() => !string.IsNullOrEmpty(item.View.Notice));

        Assert.That(IsChecked(Boxes()[0]), Is.False);
    }

    async Task Open(string markdown)
    {
        session = new FakeAgentSession();
        http = new ToggleHttpClient { Entry = new WorkspaceManifestEntry("notes", "Notes", "markdown", "notes.md", 1), Content = markdown };
        sync = new WorkspaceSync(session, http);
        session.Connect(true);
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));
        item = sync.Items["notes"];
        await TestUtil.WaitUntil(() => item.View.Ready);
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
    }

    List<VisualElement> Boxes() => item.View.Find(WorkspaceItemView.MarkdownName).Query(className: MarkdownRenderer.TaskClass).ToList();
    static bool IsChecked(VisualElement box) => box.ClassListContains(MarkdownRenderer.TaskDoneClass);
    static void Click(VisualElement element) => TestUtil.Send<ClickEvent>(element);

    sealed class ToggleHttpClient : IWorkspaceHttpClient
    {
        public WorkspaceManifestEntry Entry;
        public string Content;
        public int ContentRequests;
        public readonly List<(string id, int index, bool isChecked, int revision)> Toggles = new List<(string, int, bool, int)>();
        public TaskCompletionSource<TaskToggleResult> Gate;
        public TaskToggleResult Reply = TaskToggleResult.Ok(2);

        public Task<IReadOnlyList<WorkspaceManifestEntry>> GetManifestAsync() => Task.FromResult<IReadOnlyList<WorkspaceManifestEntry>>(new[] { Entry });

        public Task OpenWebItemAsync(string title, string url) => Task.CompletedTask;

        public Task<string> GetContentAsync(string source)
        {
            ContentRequests++;
            return Task.FromResult(Content);
        }

        public Task DeleteItemAsync(string id) => Task.CompletedTask;
        public string GetWebUrl(WorkspaceManifestEntry entry) => null;
        public Task PostScrollStateAsync(string toolCallId, WorkspaceScrollState state) => Task.CompletedTask;

        public Task<TaskToggleResult> ToggleTaskAsync(string id, int index, bool isChecked, int revision)
        {
            Toggles.Add((id, index, isChecked, revision));
            return Gate != null ? Gate.Task : Task.FromResult(Reply);
        }
    }
}
