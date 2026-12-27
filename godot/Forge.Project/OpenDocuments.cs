namespace OcarinaForge.Project;

/// <summary>What the Forge tab can have open.</summary>
public enum DocumentKind
{
    /// <summary>A conversation of the game, with the project's changes or without.</summary>
    Flow,
    /// <summary>A conversation of the author's own.</summary>
    Talk,
    /// <summary>The game's texts.</summary>
    Texts,
    /// <summary>The mod's blocks.</summary>
    Blocks,
    /// <summary>A script or a text file of the mod.</summary>
    File,
}

/// <summary>One of them.</summary>
/// <param name="Name">The flow, the own conversation's ID, or a file's path below <c>mod/</c>. Empty for the texts and the blocks, of which there is one.</param>
public sealed record ForgeDocument(DocumentKind Kind, string Name = "")
{
    /// <summary>What the list of open documents calls it.</summary>
    public string Title => Kind switch
    {
        DocumentKind.Texts => "Game texts",
        DocumentKind.Blocks => "Blocks",
        DocumentKind.File => Name[(Name.LastIndexOf('/') + 1)..],
        _ => Name,
    };

    /// <summary>Its file below the project's folder. A conversation of the game, the texts and the blocks may not have one yet.</summary>
    public string Path => Kind switch
    {
        DocumentKind.Flow => $"{ModOverlay.Folder}/{Conversations.Folder}/{Name}{Conversations.Suffix}",
        DocumentKind.Talk => OwnTalks.Shown(Name),
        DocumentKind.Texts => $"{ModOverlay.Folder}/{TextEdits.FileName}",
        DocumentKind.Blocks => $"{ModOverlay.Folder}/{ModScripts.Folder}/{Blocks.Generated}",
        _ => $"{ModOverlay.Folder}/{Name}",
    };

    /// <summary>Whether it is gone when its file is. The others are the game's, or start empty.</summary>
    public bool IsItsFile => Kind is DocumentKind.Talk or DocumentKind.File;

    /// <summary>The document that a file of the mod is opened as, or null when another part of the editor opens it.</summary>
    public static ForgeDocument? Of(ModFile? file) => file?.Kind switch
    {
        ModFileKind.Conversation => new(DocumentKind.Flow, file.Name),
        ModFileKind.Talk => new(DocumentKind.Talk, file.Name),
        ModFileKind.Texts => new(DocumentKind.Texts),
        ModFileKind.Blocks => new(DocumentKind.Blocks),
        ModFileKind.Script or ModFileKind.TextFile => new(DocumentKind.File, file.Name),
        _ => null,
    };

    /// <summary>As it is kept from one start of the editor to the next.</summary>
    public string Write() => $"{Kind} {Name}".TrimEnd();

    public static ForgeDocument? Read(string kept)
    {
        int space = kept.IndexOf(' ');
        string kind = space < 0 ? kept : kept[..space], name = space < 0 ? "" : kept[(space + 1)..];
        if (!Enum.TryParse(kind, out DocumentKind known) || !Enum.IsDefined(known)) return null;
        return known is DocumentKind.Texts or DocumentKind.Blocks == (name.Length == 0) ? new(known, name) : null;
    }
}

/// <summary>The documents open in the Forge tab, in the order they were opened, and the one that is shown.</summary>
public sealed class OpenDocuments
{
    readonly List<ForgeDocument> _all = [];

    public IReadOnlyList<ForgeDocument> All => _all;

    /// <summary>The one shown, or null when none is open.</summary>
    public ForgeDocument? Current { get; private set; }

    /// <summary>Shows a document, which is opened as the last of the list unless it is open.</summary>
    /// <returns>Whether it was opened.</returns>
    public bool Show(ForgeDocument document)
    {
        Current = document;
        if (_all.Contains(document)) return false;
        _all.Add(document);
        return true;
    }

    /// <summary>Closes a document. In place of the one shown comes the one below it, or the last one above it.</summary>
    public bool Close(ForgeDocument document)
    {
        int at = _all.IndexOf(document);
        if (at < 0) return false;
        _all.RemoveAt(at);
        if (Current == document) Current = _all.Count == 0 ? null : _all[Math.Min(at, _all.Count - 1)];
        return true;
    }

    /// <summary>A document goes on under another name, in its place. One that is open under that name already is the same one then.</summary>
    public bool Rename(ForgeDocument from, ForgeDocument to)
    {
        int at = _all.IndexOf(from);
        if (at < 0 || from == to) return false;
        if (_all.Contains(to)) _all.RemoveAt(at);
        else _all[at] = to;
        if (Current == from) Current = to;
        return true;
    }

    /// <summary>What a document is called in the list: two files of one name each have their folder with it.</summary>
    public string TitleOf(ForgeDocument document) =>
        document.Kind == DocumentKind.File && _all.Any(other => other != document && other.Title == document.Title) ? document.Name : document.Title;

    public string[] Write() => [.. _all.Select(document => document.Write())];

    /// <summary>The documents as they were kept. A file that is gone since is left out.</summary>
    public static OpenDocuments Read(string projectDir, IEnumerable<string> kept, string current)
    {
        var open = new OpenDocuments();
        foreach (string line in kept)
            if (ForgeDocument.Read(line) is { } document && (!document.IsItsFile || System.IO.File.Exists(System.IO.Path.Combine(projectDir, document.Path))))
                open.Show(document);
        open.Current = open._all.FirstOrDefault(document => document.Write() == current) ?? open._all.FirstOrDefault();
        return open;
    }
}
