using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// Turns a message with Forge's tag markers into BBCode pages. Page breaks, colours, and inserted values are
/// shown. The other tags (emotion, animation, pause, size, grammar) are left out.
/// </summary>
public static class MessageMarkup
{
    const string Highlight = "#ff7a59", OtherColour = "#7ec8ff";

    /// <param name="value">The text to insert for a named game value, or null when it is not known.</param>
    public static List<string> Pages(string text, Func<string, string?>? value = null)
    {
        var pages = new List<string>();
        var page = new StringBuilder();
        bool coloured = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '{' or '}' && i + 1 < text.Length && text[i + 1] == c)
            {
                page.Append(c);
                i++;
                continue;
            }
            int end = c == '{' ? text.IndexOf('}', i + 1) : -1;
            if (end < 0)
            {
                // A square bracket would start a BBCode tag.
                if (c == '[') page.Append("[lb]");
                else page.Append(c);
                continue;
            }
            var tag = text[(i + 1)..end].Split(':');
            i = end;
            if (tag.Length != 3) continue;
            switch (tag[0], tag[1])
            {
                case ("0", "4"):
                    Finish();
                    break;
                case ("0", "3"):
                    // Colour FFFF goes back to the text's own colour.
                    if (coloured) page.Append("[/color]");
                    coloured = tag[2] != "ffff";
                    if (coloured) page.Append("[color=").Append(tag[2] == "0000" ? Highlight : OtherColour).Append(']');
                    break;
                case ("2", _):
                    if (Name(tag[2]) is { } name)
                        page.Append((value?.Invoke(name) ?? $"({name})").Replace("[", "[lb]", StringComparison.Ordinal));
                    break;
            }
        }
        Finish();
        return pages;

        void Finish()
        {
            if (coloured) page.Append("[/color]");
            coloured = false;
            string done = page.ToString().Trim('\n');
            if (done.Length > 0) pages.Add(done);
            page.Clear();
        }
    }

    /// <summary>The value name in a tag's parameters: a little-endian u16 length, then the characters.</summary>
    static string? Name(string hex)
    {
        if (hex.Length < 4) return null;
        byte[] bytes;
        try { bytes = Convert.FromHexString(hex); }
        catch (FormatException) { return null; }
        int length = bytes[0] | (bytes[1] << 8);
        return length > 0 && 2 + length <= bytes.Length ? Encoding.ASCII.GetString(bytes, 2, length) : null;
    }
}
