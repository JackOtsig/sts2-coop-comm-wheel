using Godot;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace Sts2CommWheel;

/// <summary>
/// Sends and receives what players say.
///
/// WHO GETS ANYTHING. Only players who have this mod; nobody else is sent a single packet. The host
/// knows who they are from the game's join handshake, which lists everyone's mods. A client isn't
/// told what the host has, so it stays quiet until the host's hello arrives (repeated every few
/// seconds). Clients only reach each other through the host, so without the mod on the host, only
/// the game's own ping works.
///
/// Everything is small and rare, so it all goes reliable. Each game shows at most
/// <see cref="BurstLimit"/> messages a second from one player and drops the rest; the host drops
/// them before passing them on, so a flood never reaches the others.
/// </summary>
internal static class Comm
{
    private const double HelloEvery = 5;
    internal const int BurstLimit = 3;
    private const double BurstWindow = 1;
    /// <summary>Between two things this player sends, so a held key or a double click is one message.</summary>
    internal const double SendGap = 0.3;
    /// <summary>This player's own limit: a little stricter than what the others accept, so clock and network
    /// differences never make their game drop something this one showed as sent.</summary>
    private const double OwnWindow = 1.25;

    private static INetGameService? _service;
    private static bool _hostHasMod;
    private static bool _warnedProtocol;
    private static double _nextHello, _lastSent = double.NegativeInfinity;
    private static readonly HashSet<ulong> _greeted = new();
    private static readonly Dictionary<ulong, Queue<double>> _heard = new();
    private static readonly Dictionary<ulong, Queue<double>> _heardAnswers = new();
    private static readonly Dictionary<ulong, Queue<double>> _heardTyped = new();
    private static readonly HashSet<ulong> _modded = new();
    private static readonly Queue<CommSayMessage> _later = new();
    private static double _attachedAt;
    private static readonly Queue<double> _mine = new();
    internal static double Now;

    internal static ulong Me => _service?.NetId ?? 0;

    /// <summary>In a co-op game where at least one other player has the mod (as far as this game knows).</summary>
    internal static bool Connected => _service is { IsConnected: true } && (_service is NetHostGameService host ? ModdedPeers(host).Any() : _hostHasMod);

    /// <summary>Only the in-game probe sets this, to photograph the button and wheel in a solo run.</summary>
    internal static bool ForceCoop = false;

    internal static bool InCoop => RunManager.Instance?.NetService is NetHostGameService or NetClientGameService;

    internal static void Start() => _ = Loop();

    private static async Task Loop()
    {
        SceneTree? tree;
        while ((tree = Engine.GetMainLoop() as SceneTree) is null) await Task.Delay(500);
        double lastWarn = -60;
        while (true)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            Now = Time.GetTicksMsec() / 1000.0;
            try { Step(); }
            catch (Exception ex)
            {
                if (Now - lastWarn > 60) Main.Logger.Warn($"Comm Wheel step failed: {ex.Message}");
                lastWarn = Now;
            }
        }
    }

    internal static void Step()
    {
        Attach();
        if (_service is not NetHostGameService host || !host.IsConnected) return;
        // New players as soon as their join handshake says they have the mod, then everyone now and
        // then, in case a hello was lost on a bad connection.
        bool all = Now >= _nextHello;
        if (all) _nextHello = Now + HelloEvery;
        var modded = ModdedPeers(host).ToList();
        _greeted.IntersectWith(modded);                 // someone who left and comes back is greeted at once
        foreach (var id in modded)
            if (_greeted.Add(id) || all)
                SendTo(host, id, Wire.Pack(new CommHelloMessage { from = Me, target = id }));
    }

    private static void Attach()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _service) || service is not (NetHostGameService or NetClientGameService)) return;
        _service = service;
        _hostHasMod = false;
        _nextHello = 0;
        _heard.Clear();
        _heardAnswers.Clear();
        _heardTyped.Clear();
        _modded.Clear();
        Chat.Reset();
        _later.Clear();
        _attachedAt = Now;
        _greeted.Clear();
        _warnedProtocol = false;
        Main.Logger.Info("Co-op game: Comm Wheel messages go to players who have this mod.");
    }

    // ------------------------------------------------------------------ sending

    /// <summary>Says something to everyone with the mod and shows it here. False if it came too soon after the last one.
    /// Typed text goes through <see cref="Chat.Send"/>, which keeps its own pace first.</summary>
    internal static bool Say(string text, byte icon = 0, uint pointedCreature = 0, bool auto = false, bool hurry = false, bool typed = false)
    {
        text = Clean.Text(text);
        if (text.Length == 0) return true;            // nothing to say: done, and no turn used
        if (!MaySend()) return false;
        var message = new CommSayMessage
        {
            from = Me, target = 0, text = text, icon = icon, auto = auto, hurry = hurry,
            pointedCreature = pointedCreature, pointedX = typed ? CommSayMessage.TypedMark : -1, pointedY = -1,
        };
        Send(message, 0);
        Show.Say(Me, message);
        Show.TellIfAlone();
        return true;
    }

    /// <summary>Says it as soon as this player's pace allows (a check's result): never dropped by the others' limit.</summary>
    internal static void Later(string text, byte icon = 0, uint pointedCreature = 0, bool hurry = false) =>
        _later.Enqueue(new CommSayMessage { text = text, icon = icon, pointedCreature = pointedCreature, hurry = hurry });

    /// <summary>Each frame: what's waiting in <see cref="Later"/>, one at a time, at this player's pace.</summary>
    internal static void Pump()
    {
        if (_later.Count == 0) return;
        var next = _later.Peek();
        if (Say(next.text, next.icon, next.pointedCreature, hurry: next.hurry)) _later.Dequeue();
    }


    /// <summary>Seconds since this game joined or hosted the current co-op connection.</summary>
    internal static double ConnectedFor => Now - _attachedAt;

    /// <summary>
    /// This player's own pace: one thing per <see cref="SendGap"/>, and no more than the others accept in a burst.
    /// True uses up a turn.
    /// </summary>
    internal static bool MaySend()
    {
        if (Now - _lastSent < SendGap) return false;
        while (_mine.Count > 0 && Now - _mine.Peek() >= OwnWindow) _mine.Dequeue();
        if (_mine.Count >= BurstLimit) return false;
        _lastSent = Now;
        _mine.Enqueue(Now);
        return true;
    }

    /// <summary>To one player, or to everyone with the mod (target 0).</summary>
    internal static void Send<T>(T message, ulong target) where T : struct, IPacketSerializable
    {
        if (_service is null || !_service.IsConnected) return;
        var packet = Wire.Pack(message);
        if (_service is NetHostGameService host)
        {
            foreach (var id in ModdedPeers(host).ToList())
                if (target == 0 || target == id) SendTo(host, id, packet);
        }
        else if (_service is NetClientGameService client && _hostHasMod)
            client.NetClient!.SendMessageToHost(packet, packet.Length, NetTransferMode.Reliable, NetTransferMode.Reliable.ToChannelId());
    }

    private static void SendTo(NetHostGameService host, ulong peerId, byte[] packet) =>
        host.NetHost!.SendMessageToClient(peerId, packet, packet.Length, NetTransferMode.Reliable, NetTransferMode.Reliable.ToChannelId());

    /// <summary>Host only: connected players who have this mod, going by the game's join handshake.</summary>
    private static IEnumerable<ulong> ModdedPeers(NetHostGameService host) =>
        host.ConnectedPeers.Select(p => p.peerId).Where(id => host.GetVersionInfoForPeer(id)?.otherMods?.Any(m => m.StartsWith(Main.ModId + "-")) == true);

    // ------------------------------------------------------------------ receiving

    /// <summary>One of our packets arrived. Anything odd is dropped, never thrown.</summary>
    internal static void OnPacket(INetGameService service, ulong senderId, byte[] packet)
    {
        try
        {
            if (!ReferenceEquals(service, _service)) return;
            var message = Wire.Unpack(packet, out ulong from, out ulong target);
            if (message is null)
            {
                if (!_warnedProtocol) Main.Logger.Warn("Dropped a Comm Wheel packet this version can't read (another version of the mod, or a broken packet).");
                _warnedProtocol = true;
                return;
            }

            if (service is NetHostGameService host)
            {
                if (from != senderId) return;                   // a client can only speak for itself
                if (!Accept(message, from, target)) return;     // dropped here, it never reaches the others
                foreach (var id in ModdedPeers(host).ToList())
                    if (id != from && (target == 0 || target == id)) SendTo(host, id, packet);
            }
            else
            {
                _hostHasMod = true;
                _modded.Add(senderId);
                if (message is not CommHelloMessage && !Accept(message, from, target)) return;
            }

            if (from == Me || (target != 0 && target != Me)) return;
            switch (message)
            {
                case CommSayMessage say:
                    say.text = Clean.Text(say.text);
                    if (say.text.Length > 0) Show.Say(from, say);
                    break;
                case CommAskMessage ask: Checks.OnAsk(from, ask); break;
                case CommAnswerMessage answer: Checks.OnAnswer(from, answer); break;
            }
        }
        catch (Exception ex) { Main.Logger.Warn($"Bad Comm Wheel packet: {ex.Message}"); }
    }

    /// <summary>
    /// Whether to take a message at all. Only the host says hello, an answer always has one addressee, and every
    /// player gets at most <see cref="BurstLimit"/> messages a second through, of any kind.
    /// </summary>
    private static bool Accept(IPacketSerializable message, ulong from, ulong target)
    {
        bool ok = message switch
        {
            CommHelloMessage => false,
            CommAnswerMessage when target == 0 => false,
            CommAnswerMessage => Allowed(_heardAnswers, from),       // answers have their own budget: one per ask
            CommSayMessage { Typed: true } => Full(_heardTyped, from, Chat.TypedBurst, Chat.TypedWindow) is { } typed
                                              && Allowed(_heard, from) && Use(typed),
            _ => Allowed(_heard, from),
        };
        if (ok) _modded.Add(from);
        return ok;
    }

    /// <summary>At most <see cref="BurstLimit"/> in any <see cref="BurstWindow"/> seconds from one player.</summary>
    private static bool Allowed(Dictionary<ulong, Queue<double>> heard, ulong from) =>
        Full(heard, from, BurstLimit, BurstWindow) is { } times && Use(times);

    /// <summary>The player's recent times if one more fits in <paramref name="window"/> seconds, else null (nothing used).</summary>
    private static Queue<double>? Full(Dictionary<ulong, Queue<double>> heard, ulong from, int limit, double window)
    {
        if (!heard.TryGetValue(from, out var times)) heard[from] = times = new Queue<double>();
        while (times.Count > 0 && Now - times.Peek() >= window) times.Dequeue();
        return times.Count >= limit ? null : times;
    }

    private static bool Use(Queue<double> times) { times.Enqueue(Now); return true; }

    internal static string NameOf(ulong netId)
    {
        try
        {
            // The platform lookup needs the running engine; the game's own test mode has none.
            if (_service is not null && TestMode.IsOff)
            {
                string name = PlatformUtil.GetPlayerNameRaw(_service.Platform, netId);
                if (!string.IsNullOrWhiteSpace(name)) return Clean.Text(name);
            }
        }
        catch { /* fall through */ }
        return $"Player {netId}";
    }
}
