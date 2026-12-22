using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>
/// Questions to every player's game, answered by each game from its own state:
///   * damage: the most damage each player can do this turn (to the pointed-at enemy if there is one);
///   * danger: the damage each player could take this turn, after their block.
/// The asker collects answers for <see cref="Window"/> seconds, then says one combined line for everyone, e.g.
/// "Team can deal 47 (Kim 20 · Sam 27)" or "47 vs Gremlin Leader 52 HP: 5 short (...)". The team total is always there.
/// Players without the mod, or who don't answer in time, show as "?".
/// </summary>
internal static class Checks
{
    internal enum Kind : byte { Damage = 1, Danger = 2 }

    internal const double Window = 1.0;
    private const int NameLength = 12;

    private sealed class Open
    {
        public Kind Kind;
        public Creature? Target;
        public byte Icon;
        public readonly Dictionary<ulong, (int Value, bool About)> Answers = new();
    }

    private static readonly Dictionary<uint, Open> _open = new();
    private static uint _next;

    /// <summary>Asks everyone, answers for this player at once, and says the result after the window.</summary>
    internal static void Ask(Kind kind, Creature? target, byte icon)
    {
        if (!CombatManager.Instance.IsInProgress || Dynamic.Me is not { } me) return;
        if (!Comm.MaySend()) return;
        uint ask = ++_next;
        var open = new Open { Kind = kind, Target = target, Icon = icon };
        _open[ask] = open;
        var mine = Answer(kind, target?.CombatId ?? 0, out bool about);
        if (mine is { } m) open.Answers[me.NetId] = (m, about);
        Comm.Send(new CommAskMessage { from = Comm.Me, target = 0, ask = ask, kind = (byte)kind, pointedCreature = target?.CombatId ?? 0 }, 0);
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree is null) { Finish(ask); return; }
        tree.CreateTimer(Window).Timeout += () => Finish(ask);
    }

    internal static void OnAsk(ulong from, CommAskMessage ask)
    {
        if (!ModMenuPage.On) return;                  // switched off: this player isn't taking part
        var value = Answer((Kind)ask.kind, ask.pointedCreature, out bool about);
        Comm.Send(new CommAnswerMessage { from = Comm.Me, target = from, ask = ask.ask, value = value ?? 0, about = about, known = value is not null }, from);
    }

    internal static void OnAnswer(ulong from, CommAnswerMessage answer)
    {
        if (!_open.TryGetValue(answer.ask, out var open) || !answer.known) return;
        open.Answers[from] = (Math.Clamp(answer.value, 0, 9999), answer.about);
    }

    /// <summary>This game's own answer, or null when it can't say (not in this fight).</summary>
    private static int? Answer(Kind kind, uint targetId, out bool about)
    {
        about = false;
        if (!CombatManager.Instance.IsInProgress || Dynamic.Me is not { } me || me.PlayerCombatState is null) return null;
        var target = targetId == 0 ? null : me.Creature.CombatState?.Enemies.FirstOrDefault(e => e.CombatId == targetId);
        return kind switch
        {
            Kind.Damage => Dynamic.BestOfHand(me, target, block: false, out about),
            Kind.Danger => Math.Max(0, Dynamic.Incoming(me) - me.Creature.Block),
            _ => null,
        };
    }

    private static void Finish(uint ask)
    {
        if (!_open.Remove(ask, out var open)) return;
        var players = RunManager.Instance.DebugOnlyGetState()?.Players.Select(p => p.NetId).ToList() ?? [];
        // A name and its number never break apart on two lines.
        // First names, unless two players share one: then their names, cut to 12 letters.
        var shortNames = players.ToDictionary(id => id, id => Short(Comm.NameOf(id)));
        if (shortNames.Values.Distinct().Count() < shortNames.Count)
            foreach (var id in players) shortNames[id] = Clean.Cut(Comm.NameOf(id), NameLength).Replace(' ', '\u00A0');
        string Each(ulong id) => $"{shortNames[id]}\u00A0{(open.Answers.TryGetValue(id, out var a) ? a.Value.ToString() : "?")}";
        string list = string.Join(L.T(" · "), players.Select(Each));
        bool about = open.Answers.Values.Any(a => a.About);
        int total = open.Answers.Values.Sum(a => a.Value);
        string text = open.Kind switch
        {
            Kind.Damage when open.Target is { } t => L.F("{0} ({1})", Gap(total, about, t), list),
            Kind.Damage => L.F("{0} ({1})", about ? L.F("Team can deal about {0}", total) : L.F("Team can deal {0}", total), list),
            _ => L.F("Could take: {0}", list),
        };
        Comm.Later(text, open.Icon, open.Target?.CombatId ?? 0);       // at this player's pace, like everything they send
    }

    // "32 vs Gremlin Leader 52 HP + 10 block: 30 short". Card previews never take Block off, so it's added here.
    private static string Gap(int total, bool about, Creature target)
    {
        string name = Names.Of(target) ?? L.T("that one");
        int hp = target.CurrentHp, block = target.Block, need = hp + block;
        string dealt = about ? L.F("about {0}", total) : total.ToString();
        string health = block > 0 ? L.F("{0} HP + {1} block", hp, block) : L.F("{0} HP", hp);
        return total >= need ? L.F("{0} vs {1} {2}: enough", dealt, name, health)
                             : L.F("{0} vs {1} {2}: {3} short", dealt, name, health, need - total);
    }

    // The first word, at most 12 letters: "Kim", "Sam".
    private static string Short(string name) => Clean.Cut(name.Trim().Split(' ')[0], NameLength);
}
