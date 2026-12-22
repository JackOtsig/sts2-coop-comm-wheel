using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>
/// The numbers dynamic pings fill in, read from this player's own game. Nothing here changes the game: the damage
/// and block sums borrow the game's own card preview (the number the card would show against that enemy, with
/// Strength, Vulnerable, Weak and enchantments in), then put the cards' previews back as they were.
///
/// shortcut: damage and block are the best mix of cards in hand for the energy there is now. Draw, energy gain,
/// X-cost cards and random effects aren't followed through, and then the number is marked "about". Upgrade only if
/// it misleads in play.
/// </summary>
internal static class Dynamic
{
    internal static Player? Me
    {
        get
        {
            try { return LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState()); }
            catch { return null; }
        }
    }

    /// <summary>The value of one token, or null when this game can't say (not in a fight, no target...).</summary>
    internal static string? Token(string name, Creature? target)
    {
        var me = Me;
        if (me is null) return null;
        var c = me.Creature;
        var combat = me.PlayerCombatState;
        bool fight = CombatManager.Instance.IsInProgress && combat is not null;
        switch (name)
        {
            case "hp": return c.CurrentHp.ToString();
            case "maxhp": return c.MaxHp.ToString();
            case "gold": return me.Gold.ToString();
            case "deck": return me.Deck.Cards.Count.ToString();
            case "potions":
                var potions = me.PotionSlots.Where(p => p is not null).Select(p => Names.TitleOf(p)).Where(t => t is not null).ToList();
                return potions.Count == 0 ? L.T("no potions") : string.Join(", ", potions);
            case "boss":
                try { return Names.TitleOf(RunManager.Instance.DebugOnlyGetState()?.Act.BossEncounter) ?? null; }
                catch { return null; }
            case "block": return fight ? c.Block.ToString() : null;
            case "energy": return fight ? combat!.Energy.ToString() : null;
            case "handsize": return fight ? combat!.Hand.Cards.Count.ToString() : null;
            case "incoming": return fight ? Incoming(me).ToString() : null;
            case "unblocked": return fight ? Math.Max(0, Incoming(me) - c.Block).ToString() : null;
            case "damage": return fight ? About(BestOfHand(me, target, block: false, out bool a), a) : null;
            case "maxblock": return fight ? About(BestOfHand(me, null, block: true, out bool b), b) : null;
            case "targethp":
                // "52 HP" or "52 HP, 10 block": block soaks damage first, so it belongs with the HP.
                return target is null ? null : target.Block > 0 ? L.F("{0} HP, {1} block", target.CurrentHp, target.Block) : L.F("{0} HP", target.CurrentHp);
            case "status": return target is null ? null : Status(target);
            default: return null;
        }
    }

    private static string About(int value, bool about) => about ? L.F("about {0}", value) : value.ToString();

    /// <summary>Every enemy attack as if it were aimed at this player: the game works intents out against all players.</summary>
    internal static int Incoming(Player me)
    {
        int sum = 0;
        var state = me.Creature.CombatState;
        if (state is null) return 0;
        foreach (var enemy in state.Enemies.Where(e => e.IsAlive && e.Monster is not null))
            foreach (var intent in enemy.Monster!.NextMove.Intents.OfType<MegaCrit.Sts2.Core.MonsterMoves.Intents.AttackIntent>())
                sum += intent.GetTotalDamage([me.Creature], enemy);
        return sum;
    }

    /// <summary>"Vulnerable 2, Weak 1, Poison 7": the target's debuffs, then its other powers.</summary>
    private static string Status(Creature target)
    {
        var parts = target.Powers.OrderBy(p => p.Type == PowerType.Debuff ? 0 : 1)
            .Select(p => (Names.TitleOf(p), p.DisplayAmount)).Where(p => p.Item1 is not null)
            .Select(p => p.DisplayAmount != 0 ? $"{p.Item1} {p.DisplayAmount}" : p.Item1!).ToList();
        return parts.Count == 0 ? L.T("nothing on it") : string.Join(", ", parts);
    }

    /// <summary>
    /// The most damage (or block) the cards in hand can make with the energy there is: each playable card's preview
    /// value, then the best mix that fits the energy (a small knapsack: at most 10 cards, a handful of energy).
    /// </summary>
    internal static int BestOfHand(Player me, Creature? target, bool block, out bool about)
    {
        about = false;
        var combat = me.PlayerCombatState;
        if (combat is null) return 0;
        int energy = Math.Max(0, combat.Energy);
        var items = new List<(int Cost, int Value)>();
        foreach (var card in combat.Hand.Cards.ToList())
        {
            if (!block && card.Type != CardType.Attack) continue;
            bool playable;
            try { playable = card.CanPlay(); } catch { playable = false; }
            if (!playable) continue;
            int value = PreviewSum(card, block ? null : target, block);
            if (value <= 0) continue;
            int cost;
            if (card.EnergyCost.CostsX) { cost = energy; about = true; }
            else cost = Math.Max(0, card.EnergyCost.GetWithModifiers(CostModifiers.All));
            if (card.DynamicVars.Keys.Any(k => k.Contains("Card") || k.Contains("Energy") || k.Contains("Draw"))) about = true;
            items.Add((cost, value));
        }
        return Best(items, energy);
    }

    /// <summary>The most value from items that fit the energy, each used at most once (0/1 knapsack).</summary>
    internal static int Best(IReadOnlyList<(int Cost, int Value)> items, int energy)
    {
        energy = Math.Max(0, energy);
        var best = new int[energy + 1];
        foreach (var (cost, value) in items)
            for (int e = energy; e >= Math.Max(0, cost); e--)
                best[e] = Math.Max(best[e], best[e - Math.Max(0, cost)] + value);
        return best[energy];
    }

    /// <summary>What the card would show: its damage (times its hits) or its block, against the target if there is one.</summary>
    private static int PreviewSum(CardModel card, Creature? target, bool block)
    {
        try
        {
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, target, card.DynamicVars);
            decimal sum = 0, hits = 1;
            foreach (var v in card.DynamicVars.Values)
            {
                if (block ? v is BlockVar : v is DamageVar or CalculatedDamageVar) sum += v.PreviewValue;
                else if (v.GetType().Name is "HitCountVar" or "RepeatVar") hits = Math.Max(1, v.PreviewValue);   // by name: the regular game has no HitCountVar
            }
            return (int)Math.Round(sum * hits);
        }
        catch { return 0; }
        finally
        {
            // Back to what the hand shows when nothing is aimed at.
            try { card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars); } catch { }
        }
    }
}
