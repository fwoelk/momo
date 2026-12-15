using System.Collections.Generic;
using System.Text;

/// <summary>
/// The cutter of <see cref="AgentVoice"/> (#53): follows a reply while it streams, and cuts it into the pieces that are
/// spoken while the rest still arrives (#30, ADR 0012, amended 2026-10-19). Everything the agent writes is spoken as it
/// arrives; a holding remark is simply the start of the reply, and nothing is filtered out of it (ADR 0014).
/// When a reply buffer is replaced or updated non-monotonically, it continues from the next segment without skipping text
/// or repeating sentences (#171).
/// The text is cut at sentence ends (<c>.</c>, <c>!</c>, <c>?</c> or <c>…</c> followed by whitespace, or ending what
/// has arrived, as the agent may pause there for a tool) and at paragraph breaks; a piece shorter than
/// <see cref="MinPieceLength"/> is joined with the next, except the first, which goes out at once. A number like "3.5"
/// is not cut; an abbreviation like "e.g." may be.
/// </summary>
public class StreamedReply
{
    public const int MinPieceLength = 20;

    readonly StringBuilder shown = new StringBuilder();   // the text released so far
    int soFarOffset;     // where the current soFar text begins in shown (#171)
    int read;            // how much of the reply has been looked at
    int pieceStart;      // where the next piece to speak begins in the text shown
    bool pieceTaken;     // the first piece goes out at once, whatever its length

    /// <summary>Call with the reply so far whenever more of it has arrived. Returns the pieces to speak now, in order.</summary>
    public List<string> Arrived(string soFar)
    {
        var speak = new List<string>();
        if (string.IsNullOrEmpty(soFar))
            return speak;

        var inShown = shown.Length - soFarOffset;
        if (inShown >= 0 && soFar.StartsWith(shown.ToString(soFarOffset, inShown)))
        {
            read = inShown;
        }
        else if (inShown >= 0 && shown.ToString(soFarOffset, inShown).StartsWith(soFar))
        {
            return speak;
        }
        else
        {
            var spokenInShown = pieceStart - soFarOffset;
            if (spokenInShown >= 0 && soFar.StartsWith(shown.ToString(soFarOffset, spokenInShown)))
            {
                shown.Length = pieceStart;
                read = spokenInShown;
            }
            else if (pieceStart > 0 && soFar.StartsWith(shown.ToString(0, pieceStart)))
            {
                soFarOffset = 0;
                shown.Length = pieceStart;
                read = pieceStart;
            }
            else
            {
                soFarOffset = shown.Length;
                pieceStart = shown.Length;
                read = 0;
                pieceTaken = false;
            }
        }

        for (; read < soFar.Length; read++)
        {
            var c = soFar[read];
            if (char.IsWhiteSpace(c) && EndsPiece(c))
                Cut(speak, false);
            shown.Append(c);
        }
        // A holding remark ends with the text that has arrived; the rest follows only after the tool.
        if (EndsSentence())
            Cut(speak, false);
        return speak;
    }

    /// <summary>Call once the reply is complete. Returns the last piece to speak; empty if nothing is left.</summary>
    public List<string> Complete()
    {
        var speak = new List<string>();
        Cut(speak, true);
        return speak;
    }

    // Whether the text shown so far ends with a sentence end, and not with one that may be part of a number ("3.")
    // or of an ellipsis ("..").
    bool EndsSentence()
    {
        var i = shown.Length - 1;
        return i >= pieceStart && ".!?…".IndexOf(shown[i]) >= 0
            && (i <= pieceStart || (!char.IsDigit(shown[i - 1]) && shown[i - 1] != '.'));
    }

    // Whether whitespace c ends a piece: it follows a sentence end, or it is the line break of an empty line.
    bool EndsPiece(char c)
    {
        var i = shown.Length - 1;
        if (i < pieceStart)
            return false;
        if (".!?…".IndexOf(shown[i]) >= 0)
            return true;
        if (c != '\n')
            return false;
        while (i >= pieceStart && (shown[i] == ' ' || shown[i] == '\t'))
            i--;
        return i >= pieceStart && shown[i] == '\n';
    }

    // Adds the text since the last piece as a piece, if it is long enough or the first, or always.
    void Cut(List<string> speak, bool always)
    {
        var piece = shown.ToString(pieceStart, shown.Length - pieceStart).Trim();
        if (piece.Length == 0 || (!always && pieceTaken && piece.Length < MinPieceLength))
            return;
        speak.Add(piece);
        pieceStart = shown.Length;
        pieceTaken = true;
    }
}
