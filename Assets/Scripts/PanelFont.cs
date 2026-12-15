using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

/// <summary>
/// Inter and JetBrains Mono (<c>Assets/Resources/Fonts</c>) for the text of the UI Toolkit panels, as dynamic SDF font assets made at runtime, so
/// that no generated glyph data is committed (ADR 0020, #275, #344). Inter uses the same faces and sampling as <see cref="UiKit"/> gives the TMP text:
/// bold (<c>&lt;b&gt;</c>, <c>-unity-font-style: bold</c>) is the semibold face, italic the italic one, from the weight table (#277).
/// </summary>
public static class PanelFont
{
    static FontAsset regular, mono;
    static bool releaseHooked;
    static readonly List<FontAsset> madeFontAssets = new List<FontAsset>();

    /// <summary>Inter regular, with its bold and italic faces, to set as <c>style.unityFontDefinition</c> of the root of a panel.</summary>
    public static FontDefinition Regular
    {
        get
        {
            if (regular == null)
            {
                regular = Create("Inter-Regular");
                // The slots of TMP's weight table, which TextCore shares: 4 regular, 7 bold.
                var table = regular.fontWeightTable;
                table[4] = new FontWeightPair { regularTypeface = regular, italicTypeface = Create("Inter-Italic") };
                table[7] = new FontWeightPair { regularTypeface = Create("Inter-SemiBold"), italicTypeface = Create("Inter-SemiBoldItalic") };
                HookRelease();
            }
            return FontDefinition.FromSDFFont(regular);
        }
    }

    /// <summary>JetBrains Mono regular, to set as <c>style.unityFontDefinition</c> on code blocks so they do not need rich text (#344).</summary>
    public static FontDefinition Mono
    {
        get
        {
            if (mono == null)
            {
                mono = Create("JetBrainsMono-Regular");
                HookRelease();
            }
            return FontDefinition.FromSDFFont(mono);
        }
    }

    static void HookRelease()
    {
        if (releaseHooked)
            return;
        releaseHooked = true;
        Application.quitting += Release;
    }

    static FontAsset Create(string name)
    {
        var asset = FontAsset.CreateFontAsset(Resources.Load<Font>("Fonts/" + name), 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        asset.name = name + " UITK SDF";
        madeFontAssets.Add(asset);
        return asset;
    }

    /// <summary>Destroys the font assets with their atlas textures and materials; the next use makes them again. Runs when the application quits.</summary>
    public static void Release()
    {
        Application.quitting -= Release;
        releaseHooked = false;
        foreach (var asset in madeFontAssets)
        {
            if (asset == null)
                continue;
            foreach (var atlas in asset.atlasTextures)
                Object.Destroy(atlas);
            Object.Destroy(asset.material);
            Object.Destroy(asset);
        }
        madeFontAssets.Clear();
        regular = null;
        mono = null;
    }
}
