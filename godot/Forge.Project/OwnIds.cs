using System.Text;

namespace OcarinaForge.Project;

/// <summary>The ids of what a mod adds to the game (its props, its actors), as Longshot takes them.</summary>
public static class OwnIds
{
    /// <summary>The longest id Longshot takes.</summary>
    public const int Longest = 24;

    public static bool Valid(string id) => id.Length is > 0 and <= Longest && char.IsAsciiLetter(id[0]) && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id made of a name (<c>picnic table</c>: <c>PicnicTable</c>) that is not taken yet.</summary>
    /// <param name="start">What an id begins with whose name begins with no letter.</param>
    public static string New(string name, string start, Func<string, bool> taken)
    {
        var id = new StringBuilder();
        bool capital = true;
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c)) { capital = true; continue; }
            id.Append(capital ? char.ToUpperInvariant(c) : c);
            capital = false;
        }
        if (id.Length == 0 || !char.IsAsciiLetter(id[0])) id.Insert(0, start);
        string made = id.ToString();
        if (made.Length > Longest) made = made[..Longest];
        string tried = made;
        for (int n = 2; taken(tried); n++)
        {
            string number = n.ToString();
            tried = made[..Math.Min(made.Length, Longest - number.Length)] + number;
        }
        return tried;
    }
}
