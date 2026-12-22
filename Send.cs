using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>What happens when a slot is picked.</summary>
internal static class Send
{
    internal static void Slot(Slot slot, bool controller = false)
    {
        byte icon = Icons.Number(slot.Icon);
        if (slot.Ping == "hurry")
        {
            // In a fight, the game's own ping: everyone sees it, with or without this mod. Outside one the game shows
            // nothing for it, so it's a message like any other.
            if (CommButton.InFight) RunManager.Instance.FlavorSynchronizer.SendEndTurnPing();
            Comm.Later(Tokens.Fill(Wheels.Words(slot), null), icon, hurry: true);
            return;
        }
        var kind = Pings.Get(slot.Ping);
        if (kind.Points || (kind.Id == "custom" && slot.PointAt)) { Pointing.Start(slot, controller); return; }
        if (Pings.Get(slot.Ping).Check is { } check) { Checks.Ask(check, null, icon); return; }
        Comm.Say(Tokens.Fill(Wheels.Words(slot), null), icon);
    }

    /// <summary>A pointed slot, once the player has picked what they mean (null: nothing, it reads "that one").</summary>
    internal static void Pointed(Slot slot, object? target)
    {
        var creature = target as Creature;
        if (Pings.Get(slot.Ping).Check is { } check) { Checks.Ask(check, creature, Icons.Number(slot.Icon)); return; }
        Comm.Say(Tokens.Fill(Wheels.Words(slot), Names.Of(target), creature), Icons.Number(slot.Icon), creature?.CombatId ?? 0);
    }
}
