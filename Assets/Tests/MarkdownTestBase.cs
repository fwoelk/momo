using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Shared setup, teardown and element helpers for PlayMode tests of markdown notes (#344).</summary>
public abstract class MarkdownTestBase
{
    protected WorkspaceItem item;

    [TearDown]
    public void TearDown()
    {
        if (item != null)
            Object.DestroyImmediate(item.gameObject);
    }

    protected async Task Show(string markdown)
    {
        item = WorkspaceItem.Spawn("note.md", markdown, Vector3.zero, Quaternion.identity, WorkspaceItem.MarkdownItemType);
        await TestUtil.WaitUntil(() => item.View.Ready);
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
    }

    protected VisualElement Root() => item.View.Find(WorkspaceItemView.MarkdownName);
    protected List<Label> Blocks() => Root().Children().Cast<Label>().ToList();

    protected static readonly IEqualityComparer<Color> ColorComparer = new ColorEq();
    class ColorEq : IEqualityComparer<Color>
    {
        public bool Equals(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f && Mathf.Abs(a.a - b.a) < 0.01f;
        public int GetHashCode(Color c) => 0;
    }
}
