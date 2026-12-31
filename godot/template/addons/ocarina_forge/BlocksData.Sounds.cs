using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What the Blocks panel knows of sounds: the project's own files, and what the game's actors can be heard making.</summary>
public partial class BlocksData : Node
{
    // (by the actor and what it sounds like: another choice in its scene is another question)
    static readonly Dictionary<(string Romfs, string Actor, string Like), IReadOnlyList<ActorKey>?> s_keys = [];

    /// <summary>
    /// The sounds an actor has of its own. Null while they are read, which begins with the first question, away from the editor's
    /// thread; <see cref="Changed"/> says when they are there. None without a dump.
    /// </summary>
    public IReadOnlyList<ActorKey>? KeysOf(string actor)
    {
        actor = actor.Trim();
        if (_dump is not { } dump || actor.Length == 0 || Blocks.InputOf(actor) is not null) return [];
        string like = Blocks.IsOwn(actor, out string id) ? Real(actor) + " " + LikeOf(id) : "";
        var asked = (dump.Romfs, actor, like);
        if (s_keys.TryGetValue(asked, out var known)) return known;
        s_keys[asked] = null;
        string project = _project;
        Task.Run(() =>
        {
            try { return SoundBlocks.KeysOf(dump, project, actor); }
            catch (Exception ex) when (ex is IOException or ImportException or InvalidOperationException or UnauthorizedAccessException) { return []; }
        }).ContinueWith(done => Callable.From(() =>
        {
            s_keys[asked] = done.IsFaulted ? [] : done.Result;
            if (IsInstanceValid(this)) Changed?.Invoke();
        }).CallDeferred());
        return null;
    }

    string LikeOf(string id)
    {
        try { return ActorSounds.OfOwn(_project, id) ?? ""; }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { return ""; }
    }

    List<string> _sounds = [];
    ulong _soundsSince;

    /// <summary>The sound files of the project outside the mod's folder (<c>res://</c>), as Godot's FileSystem has them. A list asks at every letter, so it is kept for a moment.</summary>
    public IReadOnlyList<string> SoundFiles()
    {
        ulong now = Time.GetTicksMsec();
        if (_soundsSince > 0 && now - _soundsSince < 3000) return _sounds;
        var found = new List<string>();
        Look(EditorInterface.Singleton.GetResourceFilesystem().GetFilesystem());
        _soundsSince = now;
        return _sounds = found;

        void Look(EditorFileSystemDirectory? folder)
        {
            if (folder is null) return;
            for (int i = 0; i < folder.GetFileCount(); i++)
                if (OwnMusic.IsSound(folder.GetFile(i))) found.Add(folder.GetFilePath(i));
            for (int i = 0; i < folder.GetSubdirCount(); i++)
                // (the mod's own files are listed by their paths there, and the models are thousands of files with no sound)
                if (folder.GetSubdir(i).GetPath() is not ("res://mod/" or "res://addons/" or "res://models/")) Look(folder.GetSubdir(i));
        }
    }
}
