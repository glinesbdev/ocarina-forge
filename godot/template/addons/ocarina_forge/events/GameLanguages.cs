#nullable enable
using Godot;
using System;
using System.Linq;

namespace OcarinaForge.Events;

/// <summary>
/// The languages of the game's text in <c>res://locale</c>. Godot reads every language listed in the project's settings
/// at each start, so Forge lists one and the others are read here when they are asked for.
/// </summary>
public static class GameLanguages
{
    const string Folder = "res://locale";

    /// <summary>The languages there is text for, read or not.</summary>
    public static string[] All() => (DirAccess.DirExistsAbsolute(Folder) ? DirAccess.GetFilesAt(Folder) : [])
        .Where(file => file.EndsWith(".po", StringComparison.Ordinal)).Select(file => file[..^3])
        .Union(TranslationServer.GetLoadedLocales()).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Switches to a language, reading its text when it is not read yet.</summary>
    public static void Use(string locale)
    {
        string file = $"{Folder}/{locale}.po";
        if (!TranslationServer.GetLoadedLocales().Contains(locale) && ResourceLoader.Exists(file)
            && ResourceLoader.Load<Translation>(file) is { } text)
            TranslationServer.AddTranslation(text);
        TranslationServer.SetLocale(locale);
    }
}
