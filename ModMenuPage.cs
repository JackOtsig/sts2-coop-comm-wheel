using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Godot;
using ModMenu;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>
/// Co-op Comm Wheel in SSMM (Slay the Spire Mod Menu, level 4). Every setting is this player's own: what you send
/// and what you see. Nothing here changes the game for anyone. SSMM finds this class by name, so the mod doesn't need
/// it; without SSMM the settings keep the values below.
///
/// Each wheel slot is a [SettingsIn] object (SlotPage) with four rows: Ping (a dropdown), Message, Icon (a dropdown)
/// and Point At. SSMM saves what the player changes, as "FightUp.Message" and so on.
/// </summary>
internal static class ModMenuPage
{
    // ------------------------------------------------------------------ wheel

    [Category("Wheel")]
    [DisplayName("Comm Wheel on")]
    [Description("The Ping button opens the wheel in co-op. Off: the game's own Ping button is back.")]
    public static bool On { get; set; } = true;

    [Category("Wheel")]
    [DisplayName("Hold to open the wheel")]
    [Description("Let go over a message to send it. On a controller, hold the right stick in.")]
    public static Key WheelKey { get; set; } = Key.C;

    [Category("Wheel")]
    [DisplayName("Seconds a message stays on screen")]
    [Range(2, 8)]
    public static int MessageSeconds { get; set; } = 4;

    // ------------------------------------------------------------------ chat

    [Category("Chat")]
    [DisplayName("Text chat on")]
    [Description("Off: no Chat button and the key does nothing. What the others type still shows unless you turn that off below.")]
    public static bool ChatOn { get; set; } = true;

    [Category("Chat")]
    [DisplayName("Open chat")]
    [Description("Press to type a message. Enter sends it, Esc closes.")]
    public static Key ChatKey { get; set; } = Key.T;

    [Category("Chat")]
    [DisplayName("Show what the others type")]
    [Description("Off: what the others type doesn't show. Their wheel messages still do.")]
    public static bool ShowOthersTyped { get; set; } = true;

    [Category("Chat")]
    [DisplayName("Messages kept in the list")]
    [Range(10, 50), Setting(Step = 10)]
    public static int ChatKept { get; set; } = 30;

    // ------------------------------------------------------------------ fight wheel

    [SettingsIn, Category("Fight Wheel: Up")] public static FightSlotPage FightUp => FightPages[0];
    [SettingsIn, Category("Fight Wheel: Up Right")] public static FightSlotPage FightUpRight => FightPages[1];
    [SettingsIn, Category("Fight Wheel: Right")] public static FightSlotPage FightRight => FightPages[2];
    [SettingsIn, Category("Fight Wheel: Down Right")] public static FightSlotPage FightDownRight => FightPages[3];
    [SettingsIn, Category("Fight Wheel: Down")] public static FightSlotPage FightDown => FightPages[4];
    [SettingsIn, Category("Fight Wheel: Down Left")] public static FightSlotPage FightDownLeft => FightPages[5];
    [SettingsIn, Category("Fight Wheel: Left")] public static FightSlotPage FightLeft => FightPages[6];
    [SettingsIn, Category("Fight Wheel: Up Left")] public static FightSlotPage FightUpLeft => FightPages[7];

    // ------------------------------------------------------------------ run wheel

    [SettingsIn, Category("Run Wheel: Up")] public static RunSlotPage RunUp => RunPages[0];
    [SettingsIn, Category("Run Wheel: Up Right")] public static RunSlotPage RunUpRight => RunPages[1];
    [SettingsIn, Category("Run Wheel: Right")] public static RunSlotPage RunRight => RunPages[2];
    [SettingsIn, Category("Run Wheel: Down Right")] public static RunSlotPage RunDownRight => RunPages[3];
    [SettingsIn, Category("Run Wheel: Down")] public static RunSlotPage RunDown => RunPages[4];
    [SettingsIn, Category("Run Wheel: Down Left")] public static RunSlotPage RunDownLeft => RunPages[5];
    [SettingsIn, Category("Run Wheel: Left")] public static RunSlotPage RunLeft => RunPages[6];
    [SettingsIn, Category("Run Wheel: Up Left")] public static RunSlotPage RunUpLeft => RunPages[7];

    // ------------------------------------------------------------------ debuffs on enemies

    [Category("Debuffs on Enemies")]
    [DisplayName("Send auto messages")]
    [Description("When you put a debuff on an enemy, the others are told, so they can follow up. At most two a turn.")]
    public static bool AutoOn { get; set; } = true;

    [Category("Debuffs on Enemies")]
    [DisplayName("Show the others' auto messages")]
    [Description("Off: the others' auto messages don't show. What they send from the wheel or type still does.")]
    public static bool ShowOthersAuto { get; set; } = true;

    [SettingsIn, Category("Debuffs on Enemies: Vulnerable")] public static AutoRule Vulnerable => Auto.Rules["VulnerablePower"];
    [SettingsIn, Category("Debuffs on Enemies: Weak")] public static AutoRule Weak => Auto.Rules["WeakPower"];
    [SettingsIn, Category("Debuffs on Enemies: Knockdown")] public static AutoRule Knockdown => Auto.Rules["KnockdownPower"];
    [SettingsIn, Category("Debuffs on Enemies: Flanking")] public static AutoRule Flanking => Auto.Rules["FlankingPower"];
    [SettingsIn, Category("Debuffs on Enemies: Tag Team")] public static AutoRule TagTeam => Auto.Rules["TagTeamPower"];
    [SettingsIn, Category("Debuffs on Enemies: Doom")] public static AutoRule Doom => Auto.Rules["DoomPower"];
    [SettingsIn, Category("Debuffs on Enemies: Debilitate")] public static AutoRule Debilitate => Auto.Rules["DebilitatePower"];
    [SettingsIn, Category("Debuffs on Enemies: Poison")] public static AutoRule Poison => Auto.Rules["PoisonPower"];
    [SettingsIn, Category("Debuffs on Enemies: Strength Loss")] public static AutoRule StrengthLoss => Auto.Rules["StrengthLoss"];

    [Category("Debuffs on Enemies: Others")]
    [DisplayName("Rarer debuffs to announce")]
    [Description("Mostly for your own combos. They share the message below.")]
    [Setting(Choices = nameof(OtherDebuffs))]
    public static HashSet<string> OthersOn { get => Auto.OthersOn; set => Auto.OthersOn = value ?? []; }

    [Category("Debuffs on Enemies: Others")]
    [DisplayName("Message")]
    [Description("{target} is the enemy, {debuff} the debuff.")]
    public static string OthersMessage { get => Auto.OthersMessage; set => Auto.OthersMessage = Clean.Cut(value ?? "", Clean.SlotLength); }

    private static IEnumerable<(string Value, string Label, string Group)> OtherDebuffs() =>
        Auto.Others.Select(o => (o.Id, L.T(o.Name), ""));

    // ------------------------------------------------------------------

    private static readonly FightSlotPage[] FightPages = Enumerable.Range(0, 8).Select(i => new FightSlotPage(i)).ToArray();
    private static readonly RunSlotPage[] RunPages = Enumerable.Range(0, 8).Select(i => new RunSlotPage(i)).ToArray();

    internal static string Translate(string english) => L.T(english);
}

/// <summary>
/// The rules both wheels' slot pages share. Picking a ping writes its message, icon and pointing in, unless the
/// player has written their own message, so a saved message always survives (SSMM puts Ping back before Message).
/// </summary>
internal static class SlotRules
{
    internal static void SetPing(Slot slot, string id, Slot defaults)
    {
        var kind = Pings.Get(id);
        if (kind.Id == slot.Ping) return;
        // Rows the player set themselves are left alone: SSMM only saves the row that was changed, so anything
        // written here over the player's own choice would come back as theirs after a restart.
        bool ownWords = slot.Message.Length > 0 && slot.Message != defaults.Message && Pings.All.All(k => k.Template != slot.Message);
        bool ownIcon = slot.Icon != defaults.Icon && Pings.All.All(k => k.Icon != slot.Icon);
        slot.Ping = kind.Id;
        if (kind.Template.Length > 0 && !ownWords) slot.Message = kind.Template;
        if (kind.Icon.Length > 0 && !ownIcon) slot.Icon = kind.Icon;
        // Point At only matters for a custom message: the other pings point or don't by themselves.
    }

    internal static void SetMessage(Slot slot, string? text) => slot.Message = Clean.Cut((text ?? "").Trim(), Clean.SlotLength);

    internal static IEnumerable<(string Value, string Label, string Group)> PingChoices(bool fight) =>
        global::Sts2CommWheel.Pings.All.Where(k => fight ? k.Fight : k.Run).Select(k => (k.Id, L.T(k.Name), ""));

    internal static IEnumerable<(string Value, string Label, string Group)> IconList() =>
        Icons.All.Select(i => (i.Id, L.T(i.Name), "")).Prepend(("", L.T("No Icon"), ""));
}

/// <summary>One fight wheel slot in SSMM.</summary>
public sealed class FightSlotPage
{
    private readonly int _i;
    internal FightSlotPage(int i) => _i = i;
    private Slot S => Wheels.Fight[_i];

    [DisplayName("Ping"), Setting(Dropdown = true, Choices = nameof(PingList))]
    [Description("A plain message, or a ping that fills in numbers or asks everyone.")]
    public string Ping { get => S.Ping; set => SlotRules.SetPing(S, value, Wheels.FightDefaults()[_i]); }

    [DisplayName("Message")]
    [Description("Up to 60 letters. Blanks like {target} or {hp} fill in when it's sent.")]
    public string Message { get => S.Message; set => SlotRules.SetMessage(S, value); }

    [DisplayName("Icon"), Setting(Dropdown = true, Choices = nameof(IconList))]
    public string Icon { get => S.Icon; set => S.Icon = value ?? ""; }

    [DisplayName("Point at an enemy first")]
    [Description("For a custom message: pick the slot, then click the enemy you mean.")]
    public bool PointAt { get => S.PointAt; set => S.PointAt = value; }

    private static IEnumerable<(string Value, string Label, string Group)> PingList() => SlotRules.PingChoices(fight: true);
    private static IEnumerable<(string Value, string Label, string Group)> IconList() => SlotRules.IconList();
}

/// <summary>One run wheel slot in SSMM (everywhere but fights).</summary>
public sealed class RunSlotPage
{
    private readonly int _i;
    internal RunSlotPage(int i) => _i = i;
    private Slot S => Wheels.Run[_i];

    [DisplayName("Ping"), Setting(Dropdown = true, Choices = nameof(PingList))]
    [Description("A plain message, or a ping that fills in numbers.")]
    public string Ping { get => S.Ping; set => SlotRules.SetPing(S, value, Wheels.RunDefaults()[_i]); }

    [DisplayName("Message")]
    [Description("Up to 60 letters. Blanks like {target} or {gold} fill in when it's sent.")]
    public string Message { get => S.Message; set => SlotRules.SetMessage(S, value); }

    [DisplayName("Icon"), Setting(Dropdown = true, Choices = nameof(IconList))]
    public string Icon { get => S.Icon; set => S.Icon = value ?? ""; }

    [DisplayName("Point at something first")]
    [Description("For a custom message: pick the slot, then click the card, relic, reward, option or map node you mean.")]
    public bool PointAt { get => S.PointAt; set => S.PointAt = value; }

    private static IEnumerable<(string Value, string Label, string Group)> PingList() => SlotRules.PingChoices(fight: false);
    private static IEnumerable<(string Value, string Label, string Group)> IconList() => SlotRules.IconList();
}
