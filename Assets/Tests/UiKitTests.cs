using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// The look the windows share (#134); the uGUI builders and their tests are gone with #284.
public class UiKitTests
{
    [Test]
    public void Icons_AreUncompressedTrilinearWithMipmaps()
    {
        var icons = new[]
        {
            "ChatIcon", "GearIcon", "CloseIcon", "MicIcon", "HeardIcon", "TranscribedIcon",
            "AnalysedIcon", "ThinkingIcon", "LookingUpIcon", "RememberingIcon", "SentIcon", "SpokenIcon"
        };
        var textures = new List<Texture2D>();
        foreach (var icon in icons)
            textures.Add(Resources.Load<Texture2D>(icon));

        foreach (var texture in textures)
        {
            Assert.That(texture.mipmapCount, Is.GreaterThan(1), texture.name);
            Assert.That(texture.filterMode, Is.EqualTo(FilterMode.Trilinear), texture.name);
            Assert.That(texture.format, Is.EqualTo(TextureFormat.RGBA32), texture.name);
#if UNITY_EDITOR
            var importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(UnityEditor.AssetDatabase.GetAssetPath(texture));
            Assert.That(importer.alphaIsTransparency, Is.True, texture.name);
#endif
        }
    }
}
