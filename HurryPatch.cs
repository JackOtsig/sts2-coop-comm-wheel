using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2CommWheel;

/// <summary>
/// Hurry Up from the wheel sends the game's own ping (so players without the mod see it) and the words "Hurry up!"
/// (the game's line is "..." for the Silent). Games with the mod show one bubble, the words: the game's bubble is
/// replaced when the words arrive, and skipped when they came first. Only for a player whose words actually arrived
/// in the last moments, so a player who has the mod but switched it off still gets the game's ping seen.
/// </summary>
[HarmonyPatch(typeof(FlavorSynchronizer), "CreateEndTurnPingDialogueIfNecessary")]
internal static class HurryPatch
{
    private const double Fresh = 2.0;
    private static readonly Dictionary<ulong, double> _wordsAt = new();
    private static readonly FieldInfo? _dialogues = AccessTools.Field(typeof(FlavorSynchronizer), "_endTurnPingDialogues");

    [HarmonyPrefix]
    private static bool Before(Player player) =>
        !(_wordsAt.TryGetValue(player.NetId, out var at) && Comm.Now - at < Fresh);

    /// <summary>A player's "Hurry up!" words arrived: their game's bubble, if it's already up, gives way to them.</summary>
    internal static void WordsArrived(ulong netId)
    {
        _wordsAt[netId] = Comm.Now;
        try
        {
            if (_dialogues?.GetValue(RunManager.Instance.FlavorSynchronizer) is not System.Collections.IDictionary bubbles) return;
            foreach (System.Collections.DictionaryEntry e in bubbles)
                if (e.Key is Player p && p.NetId == netId && e.Value is NSpeechBubbleVfx b && GodotObject.IsInstanceValid(b)) b.QueueFree();
        }
        catch { /* cosmetic */ }
    }
}
