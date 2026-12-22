using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>One debuff's auto message: whether it's sent, and what it says. SSMM shows both under the debuff's heading.</summary>
public class AutoRule
{
    private string _message = "";

    [System.ComponentModel.DisplayName("Send it")]
    public bool On { get; set; }

    [System.ComponentModel.DisplayName("Message")]
    [System.ComponentModel.Description("Up to 60 letters. {target} is the enemy, {amount} how much of the debuff it has.")]
    public string Message { get => _message; set => _message = Clean.Cut((value ?? "").Trim(), Clean.SlotLength); }
}

/// <summary>
/// Auto messages: when this player puts a debuff on an enemy (or takes away its Strength), the others are told, so
/// they can follow up. Only this player's own debuffs, sent from this player's game in their words; every game sees
/// every debuff, but only the one who applied it speaks.
///
/// SPAM RULES (fixed): only when the debuff is new on that enemy or grows; once per debuff per enemy per turn; at
/// most <see cref="PerTurn"/> a turn; none while the wheel or pointing is open; and they queue behind this player's
/// own pace (Comm.MaySend), so a card that applies two debuffs sends both, a moment apart.
///
/// Reading the game's power hook changes nothing in it: the postfix only reads its arguments.
/// </summary>
internal static class Auto
{
    internal const int PerTurn = 2;

    /// <summary>The debuffs with their own switch and message, by the game's power class name, in page order.</summary>
    internal static readonly (string Id, string Name, bool On, string Template)[] Defaults =
    [
        ("VulnerablePower", "Vulnerable", true, "{target}: Vulnerable {amount}, hit it!"),
        ("WeakPower", "Weak", false, "{target}: Weak {amount}, its attacks hit softer"),
        ("KnockdownPower", "Knockdown", true, "{target} knocked down: hit it for {amount}x damage!"),
        ("FlankingPower", "Flanking", true, "Flanking {target}: your attacks on it deal {amount}x!"),
        ("TagTeamPower", "Tag Team", true, "Tag Team on {target}: next attack on it plays twice!"),
        ("DoomPower", "Doom", true, "{target} has {amount} Doom: get it to {amount} HP"),
        ("DebilitatePower", "Debilitate", false, "{target}: Vulnerable and Weak count double"),
        ("PoisonPower", "Poison", false, "{target} has {amount} Poison"),
        ("StrengthLoss", "Strength Loss", false, "{target} lost {amount} Strength"),
    ];

    /// <summary>The rarer ones, one checklist and one message between them (off by default).</summary>
    internal static readonly (string Id, string Name)[] Others =
    [
        ("StranglePower", "Strangle"), ("ShrinkPower", "Shrink"), ("DemisePower", "Demise"), ("HangPower", "Hang"),
        ("SicEmPower", "Sic 'Em"), ("OblivionPower", "Oblivion"), ("ConquerorPower", "Conqueror"), ("DislikeYouPower", "Dislike You"),
        ("FrailPower", "Frail"),
    ];

    internal const string OthersTemplate = "{target} has {debuff}";

    internal static readonly Dictionary<string, AutoRule> Rules =
        Defaults.ToDictionary(d => d.Id, d => new AutoRule { On = d.On, Message = d.Template });
    internal static HashSet<string> OthersOn = [];
    internal static string OthersMessage = OthersTemplate;

    /// <summary>The co-op debuffs: they tell the others to act this turn, so the per-turn limit never drops them.</summary>
    private static readonly HashSet<string> Urgent = ["KnockdownPower", "FlankingPower", "TagTeamPower"];

    /// <summary>Stacking debuffs wait longer for their number to settle (a Necrobinder plays Doom card after card).</summary>
    private static double Settle(string id) => id is "DoomPower" or "PoisonPower" ? 1.0 : 0.4;

    /// <summary>
    /// One debuff waiting to be announced, with every enemy it reached meanwhile. The words are made when it goes,
    /// from the enemies as they are then: one enemy, or "all enemies" only when every living enemy has it, with the
    /// smallest amount among them (for Doom that's the safe number to bring them all down to).
    /// </summary>
    private sealed class Pending
    {
        public string Id = "";
        public PowerModel Power = null!;
        public readonly List<Creature> Enemies = new();
        public readonly Dictionary<Creature, decimal> Lost = new();     // Strength taken from each enemy this turn
        public double Changed;
    }

    // "All enemies" lines: fixed words (the debuff's own message is about one enemy).
    private static string AllTemplate(string id) => id switch
    {
        "DoomPower" => "All enemies have {amount}+ Doom: get them to {amount} HP",
        "StrengthLoss" => "All enemies lost {amount} Strength",
        "WeakPower" => "All enemies: Weak {amount}, their attacks hit softer",
        "PoisonPower" => "All enemies have {amount}+ Poison",
        _ => "All enemies: {debuff} {amount}, hit them!",
    };

    private static readonly List<Pending> _pending = new();
    private static readonly HashSet<(string, uint)> _saidThisTurn = new();
    private static object? _turnOf;
    private static int _turn = -1, _sentThisTurn;

    /// <summary>A power changed on someone. Called from the game's hook with what it was given.</summary>
    internal static void PowerChanged(PowerModel power, decimal amount, Creature? applier)
    {
        if (!ModMenuPage.On || !ModMenuPage.AutoOn || amount == 0 || !(Comm.InCoop || Comm.ForceCoop)) return;
        // Co-op Rejoin's catch-up replays old actions: their debuffs were announced the first time.
        if (RunManager.Instance?.NetService?.Type == NetGameType.Replay) return;
        var me = Dynamic.Me;
        var enemy = power.Owner;
        if (me is null || enemy is null || !enemy.IsEnemy || applier is null) return;
        if (applier.Player != me && applier.PetOwner != me) return;           // only this player's own debuffs

        string id = power.GetType().Name;
        if (id == "StrengthPower") { if (amount > 0) return; id = "StrengthLoss"; }
        else if (power.Type != PowerType.Debuff || amount < 0) return;        // new or grown debuffs only
        if (Template(id) is null) return;

        NewTurn();
        double now = Comm.Now;
        // Still waiting: the same debuff again (Doom stacking) or on another enemy (a card that hits them all).
        if (_pending.FirstOrDefault(p => p.Id == id) is { } waiting)
        {
            if (!waiting.Enemies.Contains(enemy)) waiting.Enemies.Add(enemy);
            waiting.Lost[enemy] = waiting.Lost.GetValueOrDefault(enemy) + Math.Abs(amount);
            waiting.Changed = now;
            return;
        }
        if (_saidThisTurn.Contains((id, enemy.CombatId ?? 0))) return;
        if (!Urgent.Contains(id) && _sentThisTurn + _pending.Count(p => !Urgent.Contains(p.Id)) >= PerTurn) return;
        var pending = new Pending { Id = id, Power = power, Changed = now };
        pending.Enemies.Add(enemy);
        pending.Lost[enemy] = Math.Abs(amount);
        _pending.Add(pending);
    }

    private static string? Template(string id) =>
        Rules.TryGetValue(id, out var rule) ? (rule.On && !string.IsNullOrWhiteSpace(rule.Message) ? rule.Message : null)
        : OthersOn.Contains(id) && !string.IsNullOrWhiteSpace(OthersMessage) ? OthersMessage : null;

    /// <summary>Each frame: sends what has settled, when this player's pace allows, never over the wheel.</summary>
    internal static void Pump()
    {
        if (_pending.Count == 0 || Wheel.IsOpen || Pointing.Active) return;
        NewTurn();
        if (!CombatManager.Instance.IsInProgress) { _pending.Clear(); return; }
        var next = _pending.FirstOrDefault(p => Comm.Now - p.Changed >= Settle(p.Id));
        if (next is null) return;
        var template = Template(next.Id);
        var hit = next.Enemies.Where(e => e.IsAlive).ToList();                // a debuff on an enemy the card killed isn't news
        if (template is null || hit.Count == 0) { _pending.Remove(next); return; }

        int AmountOn(Creature e) => next.Id == "StrengthLoss" ? (int)next.Lost.GetValueOrDefault(e)
            : e.Powers.FirstOrDefault(p => p.GetType() == next.Power.GetType())?.DisplayAmount ?? 0;

        var first = hit[0];
        // From a living enemy: a dead one's combat state is gone.
        var living = first.CombatState?.Enemies.Where(e => e.IsAlive).ToList() ?? hit;
        bool all = hit.Count >= 2 && living.All(hit.Contains);
        string text = (all ? L.T(AllTemplate(next.Id)) : L.T(template))
            .Replace("{amount}", (all ? hit.Min(AmountOn) : AmountOn(first)).ToString())
            .Replace("{debuff}", Names.TitleOf(next.Power) ?? next.Id);
        text = Tokens.Fill(text, Names.Of(first) ?? L.T("that one"), first);
        if (!Comm.Say(text, Icons.Number("debuff"), all ? 0 : first.CombatId ?? 0, auto: true)) return;   // too soon: next frame
        _pending.Remove(next);
        foreach (var e in all ? hit : [first]) _saidThisTurn.Add((next.Id, e.CombatId ?? 0));
        // Some enemies, not all: the first is announced now, the others each get their own line next.
        if (!all)
            foreach (var e in hit.Skip(1))
            {
                var rest = new Pending { Id = next.Id, Power = e.Powers.FirstOrDefault(p => p.GetType() == next.Power.GetType()) ?? next.Power, Changed = 0 };
                rest.Enemies.Add(e);
                rest.Lost[e] = next.Lost.GetValueOrDefault(e);
                _pending.Add(rest);
            }
        if (!Urgent.Contains(next.Id)) _sentThisTurn++;
    }

    // A new turn, or a new fight (the turn number starts at 1 again), clears the counts.
    private static void NewTurn()
    {
        var combat = Dynamic.Me?.PlayerCombatState;
        int turn = combat?.TurnNumber ?? -1;
        if (turn == _turn && ReferenceEquals(combat, _turnOf)) return;
        (_turn, _turnOf) = (turn, combat);
        _sentThisTurn = 0;
        _saidThisTurn.Clear();
        _pending.Clear();
    }
}

/// <summary>Reads the game's "a power's amount changed" hook, which every power change goes through.</summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPowerAmountChanged))]
internal static class PowerChangedPatch
{
    [HarmonyPostfix]
    private static void After(PowerModel power, decimal amount, Creature? applier)
    {
        try { Auto.PowerChanged(power, amount, applier); }
        catch (Exception ex) { Main.Logger.Warn($"Comm Wheel auto message skipped: {ex.Message}"); }
    }
}
