#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OcarinaForge.Events;

/// <summary>
/// Plays a flow without a screen and prints what it says, for <c>--play-event</c>. Each question takes the next of
/// the given answers, then the first. Waits take no time.
/// </summary>
public static class TranscriptPlayer
{
    sealed class View(Queue<int> answers) : IDialogueView
    {
        public Task ShowPage(string speaker, string bbcode)
        {
            GD.Print($"play say {speaker}: {bbcode.Replace('\n', ' ')}");
            return Task.CompletedTask;
        }

        public Task<int> Choose(string[] choices)
        {
            int pick = answers.Count > 0 ? Math.Clamp(answers.Dequeue(), 0, choices.Length - 1) : 0;
            GD.Print($"play choose {pick} of {string.Join(" | ", choices)}");
            return Task.FromResult(pick);
        }

        public void Close()
        {
        }

        public Task Fade(bool cover, bool white, double seconds)
        {
            GD.Print($"play fade {(cover ? "out" : "in")} {(white ? "white" : "black")}");
            return Task.CompletedTask;
        }
    }

    /// <summary>0 when the flow ran to its end without waiting for anything outside it.</summary>
    public static int Play(string flowName, string entry, IEnumerable<int> answers, string locale)
    {
        var type = typeof(EventFlow).Assembly.GetType($"OcarinaForge.Events.{flowName}");
        if (type is null || !type.IsSubclassOf(typeof(EventFlow)))
        {
            GD.PrintErr($"play: no event flow {flowName}. Import the event flows and build the project.");
            return 1;
        }
        TranslationServer.SetLocale(locale);
        var host = new DialogueEventHost(new View(new Queue<int>(answers)), _ => Task.CompletedTask, seed: 0);
        host.Noted += line => GD.Print($"play note {line}");
        var run = ((EventFlow)Activator.CreateInstance(type)!).Run(host, entry);
        if (!run.IsCompleted)
        {
            GD.PrintErr("play: the flow did not finish");
            return 1;
        }
        if (run.IsFaulted)
        {
            GD.PrintErr($"play: {run.Exception!.InnerException!.Message}");
            return 1;
        }
        GD.Print(run.Result is { } value ? $"play ended with 0x{value:x8}" : "play ended");
        return 0;
    }
}
