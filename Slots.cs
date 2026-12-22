using Godot;
using Sts2Loc;

namespace Sts2CommWheel;

/// <summary>The eight places on a wheel, clockwise from the top. The index is the slot's position everywhere.</summary>
internal enum Dir { Up, UpRight, Right, DownRight, Down, DownLeft, Left, UpLeft }

/// <summary>One slot of a wheel: what it says and how. Public fields, so SSMM shows and saves them (ModMenuPage).</summary>
public class Slot
{
    /// <summary>A <see cref="Pings"/> id: "custom" for a plain message, else a ping that fills in numbers or asks everyone.</summary>
    public string Ping = "custom";
    public string Message = "";
    /// <summary>An <see cref="Icons"/> id, or "" for none.</summary>
    public string Icon = "";
    /// <summary>Picking it brings up the targeting arrow first.</summary>
    public bool PointAt;

    internal Slot Copy() => (Slot)MemberwiseClone();
}

/// <summary>Both wheels with the player's slots, and the defaults.</summary>
internal static class Wheels
{
    // Defaults are English: that's also the key L.T translates with, so an unedited slot speaks the sender's language.
    internal static Slot[] FightDefaults() =>
    [
        new() { Message = "Focus {target}!", Icon = "attack", PointAt = true },       // Up
        new() { Message = "I need block!", Icon = "defend" },                         // Up-right
        new() { Message = "Wait, I'm planning", Icon = "hourglass" },                 // Right
        new() { Message = "Use your potions!", Icon = "potion" },                     // Down-right
        new() { Ping = "hurry", Message = "Hurry up!", Icon = "exclaim" },            // Down
        new() { Message = "Sorry!", Icon = "slime_sad" },                             // Down-left
        new() { Message = "Thanks!", Icon = "heart" },                                // Left
        new() { Message = "Nice!", Icon = "thumb_up" },                               // Up-left
    ];

    internal static Slot[] RunDefaults() =>
    [
        new() { Message = "Ready!", Icon = "thumb_up" },                              // Up
        new() { Ping = "go", Message = "Let's go here", Icon = "map", PointAt = true }, // Up-right
        new() { Message = "Should I pick {target}?", Icon = "question", PointAt = true }, // Right
        new() { Message = "I need to rest", Icon = "rest" },                          // Down-right
        new() { Ping = "hurry", Message = "Hurry up!", Icon = "exclaim" },            // Down
        new() { Message = "Wait for me", Icon = "hourglass" },                        // Down-left
        new() { Message = "Thanks!", Icon = "heart" },                                // Left
        new() { Message = "Your call", Icon = "happy_cultist" },                      // Up-left
    ];

    internal static readonly Slot[] Fight = FightDefaults();
    internal static readonly Slot[] Run = RunDefaults();

    /// <summary>The slot's message in this player's language when it's still a default; the player's own words otherwise.</summary>
    internal static string Words(Slot slot) => L.T(slot.Message);
}

/// <summary>
/// What a slot can be besides a plain message: every ping is offered in the slot's dropdown, none is forced on
/// the default wheels. Picking one writes its template into the slot's message, which stays editable, and turns on
/// pointing when it needs a target. Checks ask every player's game and say one combined line.
/// </summary>
internal static class Pings
{
    internal sealed record Kind(string Id, string Name, string Template, bool Fight, bool Run, bool Points, string Icon, Checks.Kind? Check = null);

    internal static readonly Kind[] All =
    [
        new("custom", "Custom Message", "", true, true, false, ""),
        new("hurry", "Hurry Up (game ping)", "Hurry up!", true, true, false, "exclaim"),
        new("damage", "Damage Check: what everyone can deal this turn", "Damage check", true, false, false, "attack", Checks.Kind.Damage),
        new("damage_at", "Damage Check on an Enemy (point at it)", "Damage check on {target}", true, false, true, "attack", Checks.Kind.Damage),
        new("danger", "Danger Check: what everyone could take this turn", "Danger check", true, false, false, "skull", Checks.Kind.Danger),
        new("kill", "My Damage on an Enemy (point at it)", "I can do {damage} to {target} ({targethp})", true, false, true, "attack"),
        new("incoming", "Damage Coming at Me", "Up to {unblocked} damage could get through my block", true, false, false, "defend"),
        new("block", "Block I Can Make", "I can block {maxblock} this turn", true, false, false, "defend"),
        new("energy", "My Energy and Hand", "{energy} energy, {handsize} cards in hand", true, false, false, "buff"),
        new("status", "Enemy's Powers (point at it)", "{target}: {status}", true, false, true, "debuff"),
        new("potions", "My Potions", "I have {potions}. Need one?", true, true, false, "potion"),
        new("hp", "My HP", "I'm at {hp}/{maxhp} HP", true, true, false, "hp"),
        new("gold", "My Gold", "I have {gold} gold", false, true, false, "gold"),
        new("deck", "My Deck Size", "{deck} cards in my deck", false, true, false, "deck"),
        new("boss", "The Act's Boss", "The boss is {boss}", false, true, false, "skull"),
        new("pick", "Should I Pick This? (point at it)", "Should I pick {target}?", false, true, true, "question"),
        new("want", "Want This? (for Co-op Reward Trading)", "Want {target}?", false, true, true, "gold"),
        new("go", "Let's Go Here (point at a map node)", "Let's go here", false, true, true, "map"),
    ];

    internal static Kind Get(string id) => All.FirstOrDefault(k => k.Id == id) ?? All[0];
}

/// <summary>Slot icons: the game's own art, loaded by path. A missing one is just left out.</summary>
internal static class Icons
{
    internal static readonly (string Id, string Name, string Path)[] All =
    [
        ("exclaim", "Exclamation", "res://images/ui/emote/exclaim.png"),
        ("question", "Question Mark", "res://images/ui/emote/question.png"),
        ("thumb_up", "Thumb Up", "res://images/ui/emote/thumb_up.png"),
        ("thumb_down", "Thumb Down", "res://images/ui/emote/thumb_down.png"),
        ("heart", "Heart", "res://images/ui/emote/heart.png"),
        ("skull", "Skull", "res://images/ui/emote/skull.png"),
        ("slime_sad", "Sad Slime", "res://images/ui/emote/slime_sad.png"),
        ("happy_cultist", "Happy Cultist", "res://images/ui/emote/happy_cultist.png"),
        ("attack", "Attack", "res://images/atlases/intent_atlas.sprites/attack/intent_attack_2.tres"),
        ("defend", "Block", "res://images/atlases/intent_atlas.sprites/intent_defend.tres"),
        ("buff", "Buff", "res://images/atlases/intent_atlas.sprites/intent_buff.tres"),
        ("debuff", "Debuff", "res://images/atlases/intent_atlas.sprites/intent_debuff.tres"),
        ("potion", "Potion", "res://images/atlases/potion_atlas.sprites/attack_potion.tres"),
        ("hourglass", "Hourglass", "res://images/atlases/ui_atlas.sprites/top_bar/timer_icon.tres"),
        ("gold", "Gold", "res://images/atlases/ui_atlas.sprites/top_bar/top_bar_gold.tres"),
        ("hp", "Health", "res://images/atlases/ui_atlas.sprites/top_bar/top_bar_heart.tres"),
        ("deck", "Deck", "res://images/atlases/ui_atlas.sprites/top_bar/top_bar_deck.tres"),
        ("map", "Map", "res://images/atlases/ui_atlas.sprites/top_bar/top_bar_map.tres"),
        ("rest", "Rest", "res://images/atlases/power_atlas.sprites/asleep_power.tres"),
        ("rest_site", "Rest Site", "res://images/atlases/ui_atlas.sprites/map/icons/map_rest.tres"),
        ("elite", "Elite", "res://images/atlases/ui_atlas.sprites/map/icons/map_elite.tres"),
        ("monster", "Monster", "res://images/atlases/ui_atlas.sprites/map/icons/map_monster.tres"),
        ("shop", "Shop", "res://images/atlases/ui_atlas.sprites/map/icons/map_shop.tres"),
        ("chest", "Treasure", "res://images/atlases/ui_atlas.sprites/map/icons/map_chest.tres"),
        ("unknown", "Unknown Room", "res://images/atlases/ui_atlas.sprites/map/icons/map_unknown.tres"),
    ];

    /// <summary>How much bigger to draw an icon on the wheel: the intent art has a lot of empty space around it.</summary>
    internal static float Scale(string id) => id is "attack" ? 1.6f : id is "defend" or "buff" or "debuff" ? 1.35f : 1f;

    /// <summary>The number sent over the network: 1-based position in <see cref="All"/>, 0 for none.</summary>
    internal static byte Number(string id) => (byte)(Array.FindIndex(All, i => i.Id == id) + 1);

    /// <summary>The art's path for a number from a packet, or null. Only paths from the list above ever come out.</summary>
    internal static string? Path(byte number) => number == 0 || number > All.Length ? null : All[number - 1].Path;

    private static readonly HashSet<int> _missing = new();

    /// <summary>
    /// Loaded each time it's needed (Godot keeps loaded art cached): the game frees shared art between rooms, so a
    /// texture kept from an earlier room can be gone.
    /// </summary>
    internal static Texture2D? Texture(byte number)
    {
        if (Path(number) is not { } path || _missing.Contains(number)) return null;
        var t = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        if (t is null && _missing.Add(number)) Main.Logger.Warn($"Icon art not found: {path}");
        return t;
    }
}
