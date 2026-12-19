using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Draws the window of <see cref="ServiceRecovery"/> (#408): one block (<c>ServiceBlock.uxml</c>) per missing service, the sentence how to
/// start the XR Claw Server (<see cref="ServiceCheck.StartServices"/>) once below them, and when it checks again. The window is as high as
/// its content.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class ServiceRecoveryView : MonoBehaviour
{
    [SerializeField] VisualTreeAsset serviceBlock;

    UIDocument document;

    UIDocument Document => document != null ? document : document = GetComponent<UIDocument>();

    /// <summary>The height of the window in meters.</summary>
    public float Height => Document.worldSpaceSize.y * UiKit.MetersPerPixel;

    /// <summary>Whether the window is drawn.</summary>
    public bool Visible
    {
        set => Document.rootVisualElement.style.visibility = value ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Shows the <paramref name="missing"/> services, on the active window.</summary>
    public void Show(IReadOnlyList<(string name, string url, string hint)> missing, int retrySeconds)
    {
        var root = Document.rootVisualElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        var services = root.Q("Services");
        services.Clear();
        foreach (var (name, url, hint) in missing)
        {
            var block = serviceBlock.Instantiate();
            block.pickingMode = PickingMode.Ignore;
            block.Q<Label>("Name").text = name;
            block.Q<Label>("Url").text = url;
            var own = block.Q<Label>("Hint");
            own.text = hint.Replace(ServiceCheck.StartServices, "").Trim();
            own.style.display = own.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            services.Add(block);
        }
        var start = root.Q<Label>("Start");
        start.text = ServiceCheck.StartServices;
        start.style.display = missing.Any(m => m.hint.Contains(ServiceCheck.StartServices)) ? DisplayStyle.Flex : DisplayStyle.None;
        root.Q<Label>("Footer").text = $"Checking again every {retrySeconds} seconds.";
        var panel = root.Q("Panel");
        panel.UnregisterCallback<GeometryChangedEvent>(FitWindow);
        panel.RegisterCallback<GeometryChangedEvent>(FitWindow);
        Fit(panel.layout.height);
    }

    void FitWindow(GeometryChangedEvent e) => Fit(e.newRect.height);

    void Fit(float height)
    {
        if (height > 0)   // laid out
            Document.worldSpaceSize = new Vector2(Document.worldSpaceSize.x, height);
    }
}
