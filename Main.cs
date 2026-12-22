using System.Reflection;
using HarmonyLib;
using StsLogger = MegaCrit.Sts2.Core.Logging.Logger;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace Sts2CommWheel;

/// <summary>
/// Co-op Comm Wheel: the ping button opens a wheel of messages each player can edit, some of which
/// point at an enemy or fill in numbers (how much damage everyone can do this turn), and the mod can
/// tell the others when you put a debuff on an enemy.
///
/// Nothing here touches game state, so it can't cause a desync, and its packets stay apart from the
/// game's own, so players with and without it can play together (see Net.cs).
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class Main
{
    public const string ModId = "Sts2CommWheel";
    public const string Version = "0.2.0";
    public const string VerifiedAgainstGameVersion = "0.111.1";

    public static StsLogger Logger { get; } = new(ModId, LogType.Generic);

    public static void Initialize()
    {
        try
        {
            new Harmony(ModId).PatchAll(Assembly.GetExecutingAssembly());
            Comm.Start();
            CommButton.Start();
            Wheel.Start();
            Logger.Info($"{ModId} {Version} initialised.");
        }
        catch (Exception ex)
        {
            Logger.Error($"{ModId} failed to initialise: {ex}");
        }
    }
}
