using System.Text.RegularExpressions;

/// <summary>
/// Makes the agent's text fit a voice and the chat window (issue #35). The agent is asked to write plain spoken
/// text (agent/SOUL.md), but an LLM does not always follow: markdown shows up literally in the chat window, which does
/// not render it, and emoji and asterisks reach the voice. Both functions remove markdown syntax (bold and italic
/// marks, headings, list bullets, inline code, links, which keep their text) and emoji; <see cref="ForSpeech"/> also
/// writes symbols out the way they are spoken, in English ("10°C" becomes "10 degrees"), and a dash as a comma: with some
/// style instructions the speech model does not end its speech after a sentence with a dash and runs on for minutes
/// (#198); a hyphen and a range like 3–5 stay. Neither shortens the text:
/// its length is the agent's job. Pure functions, so they can be applied to any piece of a reply, such as one
/// sentence while it streams (#30).
/// </summary>
public static class SpokenText
{
    static readonly (Regex pattern, string replacement)[] Markdown =
    {
        (new Regex(@"\[([^\]\n]+)\]\([^)\n]*\)"), "$1"),                  // [text](link) -> text
        (new Regex(@"(\*\*|__)(.+?)\1"), "$2"),                          // **bold**, __bold__
        (new Regex(@"(?<![\w*])\*(?=\S)([^*\n]+?)(?<=\S)\*(?![\w*])"), "$1"), // *italic*, not 2 * 3
        (new Regex(@"`([^`\n]*)`"), "$1"),                               // `code`
        (new Regex(@"^[ \t]*#{1,6}[ \t]+", RegexOptions.Multiline), ""),  // # heading
        (new Regex(@"^[ \t]*[-*•][ \t]+", RegexOptions.Multiline), ""),   // - bullet
        (new Regex(@"\*\*|__|`"), ""),                                   // marks left without a partner
        (new Regex(@"(?<!\w)\*(?=\w)|(?<=\w)\*(?!\w)"), ""),             // a lone *word or word*, not 2 * 3
    };

    // Pictographs outside the basic plane (as surrogate pairs), symbols and dingbats, and the joiners of emoji.
    static readonly Regex Emoji = new Regex(@"\uD83C[\uDC00-\uDFFF]|\uD83D[\uDC00-\uDFFF]|\uD83E[\uDC00-\uDFFF]|[☀-➿⬀-⯿️‍]");
    static readonly Regex Spaces = new Regex(@"[ \t]{2,}");
    static readonly Regex SpaceBeforePunctuation = new Regex(@"[ \t]+([.,!?;:])");

    static readonly (Regex pattern, string replacement)[] Symbols =
    {
        (new Regex(@"\s*°\s*F\b"), " degrees Fahrenheit"),
        (new Regex(@"\s*°\s*C\b"), " degrees"),
        (new Regex(@"\s*°"), " degrees"),
        (new Regex(@"\s*%"), " percent"),
        (new Regex(@"\bkm/h\b"), "kilometres per hour"),
        (new Regex(@"\s+&\s+"), " and "),
    };

    static readonly Regex DashAtStart = new Regex(@"^\s*[—–]\s*");
    // After a sentence end or a comma a dash is only a space, not a second punctuation mark.
    static readonly Regex DashAfterPunctuation = new Regex(@"(?<=[.!?…,;:])(\s*—\s*|\s+–\s+)");
    static readonly Regex Dash = new Regex(@"\s*—\s*|\s+–\s+");

    /// <summary>The text as the chat window shows it: without markdown syntax and emoji.</summary>
    public static string ForDisplay(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        foreach (var (pattern, replacement) in Markdown)
            text = pattern.Replace(text, replacement);
        text = Emoji.Replace(text, "");
        text = SpaceBeforePunctuation.Replace(Spaces.Replace(text, " "), "$1");
        return text.Trim();
    }

    /// <summary>The text as the voice speaks it: as <see cref="ForDisplay"/>, with symbols written out in English and dashes as commas.</summary>
    public static string ForSpeech(string text)
    {
        text = ForDisplay(text);
        if (string.IsNullOrEmpty(text))
            return text;
        foreach (var (pattern, replacement) in Symbols)
            text = pattern.Replace(text, replacement);
        text = DashAtStart.Replace(text, "");
        text = DashAfterPunctuation.Replace(text, " ");
        return Dash.Replace(text, ", ").TrimEnd();
    }
}
