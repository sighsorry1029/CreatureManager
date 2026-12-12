// Shared by the isolated Unity builder and the plugin. Each name is an optional audio folder.
namespace CreatureManager
{
    internal enum ModifierSound
    {
        BlinkIgnite, BlinkStartup, Vortex, ReflectionBlock, ReflectionMagic,
        DeathwardBreak, DeathwardHeal, Reaping, Vampiric,
        NecromancerCast, NecromancerRise, NecromancerStones,
        VoidLoop, VoidConnect, VoidDeparture, VoidCancel, VoidArrival,
        SoulBreak, Undodgeable, Juggernaut, Unflinching, Omen, Chameleon, Blamer
    }

    internal static class ModifierSoundAddress
    {
        internal static string Address(this ModifierSound sound, int variant) =>
            "cm_sfx_" + sound.ToString().ToLowerInvariant() + "_" + variant;
    }
}
