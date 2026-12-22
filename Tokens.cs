using System.Text.RegularExpressions;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>The {words} in a message, filled in by the sender's game when it's sent.</summary>
internal static partial class Tokens
{
    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Token();

    /// <summary>How a message reads on the wheel, before anything is filled in: "Focus (target)!", "#/# HP".</summary>
    internal static string ForWheel(string text) =>
        Token().Replace(text, m => m.Groups[1].Value == "target" ? L.T("(target)") : "#");

    /// <summary>
    /// The message with its tokens filled in from this player's game (Dynamic). {target} with nothing pointed at reads
    /// "that one"; a number this game can't say right now (outside a fight) reads "?".
    /// </summary>
    internal static string Fill(string text, string? targetName, MegaCrit.Sts2.Core.Entities.Creatures.Creature? target = null) =>
        Token().Replace(text, m => m.Groups[1].Value switch
        {
            "target" => targetName ?? L.T("that one"),
            var name => Dynamic.Token(name, target) ?? "?",
        });
}
