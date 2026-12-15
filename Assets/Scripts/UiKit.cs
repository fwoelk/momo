using UnityEngine;

/// <summary>
/// What the UI Toolkit windows share: the palette of Meta's system windows (#134), the window
/// sizes, the world size of a panel pixel, and the formats and slider scales of the values they show.
/// </summary>
public static class UiKit
{
    /// <summary>The palette of all windows, sampled from a headset screenshot of Meta's system windows (approximate).</summary>
    public static class Colors
    {
        /// <summary>A window, and the dialog: the darker grey, on which the tab headers, the cards and the buttons lie.</summary>
        public static readonly Color Surface = Hex(0xd9dce4);
        /// <summary>The lighter grey of what lies on a window: the cards of the groups, the chat log, the input field, the buttons.</summary>
        public static readonly Color Card = Hex(0xeceef5);
        /// <summary>Chips and buttons on a <see cref="Card"/>, and tracks.</summary>
        public static readonly Color Neutral = Hex(0xdfe2e8);
        /// <summary>Text and icons.</summary>
        public static readonly Color Text = Hex(0x1d1c22);
        /// <summary>Secondary text, and what is idle.</summary>
        public static readonly Color TextDim = Fade(Text, 0.55f);
        /// <summary>The highlight: the selected chip, the hint box, the pulsing busy component.</summary>
        public static readonly Color Accent = Hex(0x2b2a30);
        /// <summary>Text on <see cref="Accent"/>.</summary>
        public static readonly Color AccentText = Color.white;
        /// <summary>What is done.</summary>
        public static readonly Color Done = Hex(0x398c36);
        /// <summary>A component that failed, and what failed.</summary>
        public static readonly Color Failed = Hex(0xc93a3a);
        /// <summary>The microphone level while an utterance runs, in the mic button and the VAD tab.</summary>
        public static readonly Color LevelHot = Hex(0xd8453f);
        /// <summary>The background noise level in the VAD tab (#196).</summary>
        public static readonly Color BackgroundLine = Hex(0x2f6fd0);
        /// <summary>The speech threshold in the VAD tab (#196).</summary>
        public static readonly Color ThresholdLine = Hex(0xd8453f);
        /// <summary>The max, mean and median ticks of the meter in the VAD tab (#196).</summary>
        public static readonly Color Stat = Hex(0x8a6d00);
        /// <summary>The marks of digital silence in the timeline of the VAD tab (#196).</summary>
        public static readonly Color DigitalSilence = Hex(0x7a43c8);
        /// <summary>The knob of a slider.</summary>
        public static readonly Color Handle = Hex(0xf8f9fa);

        /// <summary><paramref name="color"/> with the given opacity.</summary>
        public static Color Fade(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }

    /// <summary>The size of the chat window; the settings window is as high, so their lower edges align.</summary>
    public static readonly Vector2 WindowSize = new Vector2(400, 500);
    /// <summary>The size of the settings window: wider than the chat window, for the four tabs and the timeline of the VAD tab (#196).</summary>
    public static readonly Vector2 SettingsWindowSize = new Vector2(540, WindowSize.y);
    /// <summary>The world size of a panel pixel of every window (the PixelsPerUnit of <c>Assets/UI/WorldSpacePanel.asset</c>).</summary>
    public const float MetersPerPixel = 0.0015f;

    /// <summary>A PAD coordinate: its sign (a minus sign, not a hyphen) and two decimals, "+0.80", "−0.42".</summary>
    public static string Signed(float value) => (value < 0 ? "\u2212" : "+") + Mathf.Abs(value).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>What a section shows before it has a value.</summary>
    public const string NotAvailable = "n.a.";

    /// <summary>The value at the position <paramref name="u"/> (0 to 1) of a logarithmic slider: min × (max / min)^u.</summary>
    public static float LogValue(float u, float min, float max) => min * Mathf.Pow(max / min, u);

    /// <summary>The position (0 to 1) of <paramref name="value"/> on a logarithmic slider, the inverse of <see cref="LogValue"/>.</summary>
    public static float LogPosition(float value, float min, float max) => Mathf.Clamp01(Mathf.Log(value / min) / Mathf.Log(max / min));
}
