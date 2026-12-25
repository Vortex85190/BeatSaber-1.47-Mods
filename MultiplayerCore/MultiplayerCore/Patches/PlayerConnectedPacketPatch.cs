using HarmonyLib;
using LiteNetLib.Utils;
using MultiplayerCore.Patchers;

namespace MultiplayerCore.Patches
{
    [HarmonyPatch(typeof(PlayerConnectedPacket))]
    internal static class PlayerConnectedPacketPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerConnectedPacket.Deserialize))]
        private static bool PrefixDeserialize(PlayerConnectedPacket __instance, NetDataReader reader)
        {
            if (NetworkConfigPatcher.Instance == null || !NetworkConfigPatcher.Instance.IsOverridingApi)
                return true;

            __instance.remoteConnectionId = reader.GetByte();
            __instance.userId = reader.GetString();
            __instance.userName = reader.GetString();
            __instance.isConnectionOwner = reader.GetBool();
            __instance.compatibilityVersion = string.Empty;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerConnectedPacket.Serialize))]
        private static bool PrefixSerialize(PlayerConnectedPacket __instance, NetDataWriter writer)
        {
            if (NetworkConfigPatcher.Instance == null || !NetworkConfigPatcher.Instance.IsOverridingApi)
                return true;

            writer.Put(__instance.remoteConnectionId);
            writer.Put(__instance.userId);
            writer.Put(__instance.userName);
            writer.Put(__instance.isConnectionOwner);
            return false;
        }
    }
}
