using System;
using System.Runtime.CompilerServices;
using BGNet.Core;
using HarmonyLib;
using LiteNetLib.Utils;
using MultiplayerCore.Patchers;

namespace MultiplayerCore.Patches
{
    /// <summary>
    /// Bridges Beat Saber 1.47.0 wire protocol changes back to the 1.37–1.40.x BeatTogether wire format
    /// whenever connecting to a custom multiplayer server (NetworkConfigPatcher.IsOverridingApi == true):
    /// 1. PlayerIdentityPacket field order:
    ///    - 1.37–1.40 / BeatTogether: playerState -> playerAvatar -> random -> publicEncryptionKey
    ///    - 1.47.0:                   playerState -> random -> publicEncryptionKey -> (playerAvatar + activeHand)
    /// 2. InternalMessageType 10/11/12 IDs:
    ///    - 1.37–1.40 / BeatTogether: 10=PlayerAvatarUpdate, 11=Ping, 12=Pong
    ///    - 1.47.0:                   10=Ping, 11=Pong, 12=GameSpecificMessageType sub-serializer
    /// 3. Suppresses 1.47-only PlayerControllerDataPacket sends (not recognized by 1.37–1.40 servers/clients).
    /// Official servers (IsOverridingApi == false) keep the native 1.47.0 protocol untouched.
    /// </summary>
    [HarmonyPatch(typeof(PlayerIdentityPacket<BeatSaberPlayerIdentityPacketData>))]
    internal static class PlayerIdentityPacketCompatPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerIdentityPacket<BeatSaberPlayerIdentityPacketData>.Serialize))]
        private static bool PrefixSerialize(PlayerIdentityPacket<BeatSaberPlayerIdentityPacketData> __instance, NetDataWriter writer)
        {
            if (NetworkConfigPatcher.Instance == null || !NetworkConfigPatcher.Instance.IsOverridingApi)
                return true;

            __instance.playerState.Serialize(writer);
            __instance.gameSpecificData.playerAvatar.Serialize(writer);
            __instance.random.Serialize(writer);
            __instance.publicEncryptionKey.Serialize(writer);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerIdentityPacket<BeatSaberPlayerIdentityPacketData>.Deserialize))]
        private static bool PrefixDeserialize(PlayerIdentityPacket<BeatSaberPlayerIdentityPacketData> __instance, NetDataReader reader)
        {
            if (NetworkConfigPatcher.Instance == null || !NetworkConfigPatcher.Instance.IsOverridingApi)
                return true;

            __instance.playerState = PlayerStateHash.Deserialize(reader);
            MultiplayerAvatarsData avatar = MultiplayerAvatarsData.Deserialize(reader);
            __instance.gameSpecificData = new BeatSaberPlayerIdentityPacketData(avatar, default);
            __instance.random.Deserialize(reader);
            __instance.publicEncryptionKey.Deserialize(reader);
            return false;
        }
    }

    [HarmonyPatch(typeof(BeatSaberConnectedPlayerManager))]
    internal static class BeatSaberConnectedPlayerManagerCompatPatch
    {
        private sealed class RemapState { public bool Remapped; }
        private static readonly ConditionalWeakTable<BeatSaberConnectedPlayerManager, RemapState> _states = new();

        private const ConnectedPlayerManager.InternalMessageType LegacyAvatarUpdate = (ConnectedPlayerManager.InternalMessageType)10;
        private const ConnectedPlayerManager.InternalMessageType LegacyPing = (ConnectedPlayerManager.InternalMessageType)11;
        private const ConnectedPlayerManager.InternalMessageType LegacyPong = (ConnectedPlayerManager.InternalMessageType)12;

        [HarmonyPostfix]
        [HarmonyPatch(MethodType.Constructor, new[]
        {
            typeof(ITimeProvider),
            typeof(ITaskUtility),
            typeof(IConnectionManager),
            typeof(IConnectedPlayerFactory<IBeatSaberConnectedPlayer, BeatSaberConnectedPlayer, BeatSaberPlayerIdentityPacketData>)
        })]
        private static void PostfixCtor(BeatSaberConnectedPlayerManager __instance)
        {
            if (NetworkConfigPatcher.Instance == null || !NetworkConfigPatcher.Instance.IsOverridingApi)
                return;

            try
            {
                var serializer = __instance._messageSerializer;
                if (serializer == null)
                    return;

                // Remove 1.47.0 IDs: 10=Ping, 11=Pong, 12=GameSpecificMessageType sub-serializer
                serializer.UnregisterCallback<PingPacket>((ConnectedPlayerManager.InternalMessageType)10);
                serializer.UnregisterCallback<PongPacket>((ConnectedPlayerManager.InternalMessageType)11);
                if (__instance._beatSaberMessageSerializer != null)
                {
                    __instance._beatSaberMessageSerializer.UnregisterCallback<PlayerAvatarPacket>((BeatSaberConnectedPlayerManager.BeatSaberMessageType)0);
                    __instance._beatSaberMessageSerializer.UnregisterCallback<PlayerControllerDataPacket>((BeatSaberConnectedPlayerManager.BeatSaberMessageType)1);
                    serializer.UnregisterSubSerializer((ConnectedPlayerManager.InternalMessageType)12, __instance._beatSaberMessageSerializer);
                }

                // Register 1.37–1.40.x / BeatTogether wire IDs: 10=PlayerAvatarUpdate, 11=Ping, 12=Pong
                serializer.RegisterCallback<PlayerAvatarPacket>(
                    LegacyAvatarUpdate,
                    __instance.HandlePlayerAvatarUpdate,
                    PlayerAvatarPacket.pool.Obtain);
                serializer.RegisterCallback<PingPacket>(
                    LegacyPing,
                    __instance.HandlePing,
                    PingPacket.pool.Obtain);
                serializer.RegisterCallback<PongPacket>(
                    LegacyPong,
                    __instance.HandlePong,
                    PongPacket.pool.Obtain);

                _states.GetOrCreateValue(__instance).Remapped = true;
                Plugin.Logger.Info("Remapped BeatSaberConnectedPlayerManager wire IDs to BeatTogether/1.40 format (10=Avatar, 11=Ping, 12=Pong).");
            }
            catch (Exception ex)
            {
                Plugin.Logger.Error($"Failed to remap BeatSaberConnectedPlayerManager for BeatTogether compat: {ex}");
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(BeatSaberConnectedPlayerManager.SetLocalPlayerActiveHand))]
        private static bool PrefixSetLocalPlayerActiveHand(BeatSaberConnectedPlayerManager __instance, MultiplayerActiveHand activeHand)
        {
            if (!_states.TryGetValue(__instance, out var st) || !st.Remapped)
                return true;

            // Update local state without sending 1.47-only PlayerControllerDataPacket to 1.40/BeatTogether servers
            __instance._localPlayerActiveHand = activeHand;
            __instance._localPlayer?.SetActiveHand(activeHand);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(BeatSaberConnectedPlayerManager.DisposeGameSpecificResources))]
        private static bool PrefixDisposeGameSpecificResources(BeatSaberConnectedPlayerManager __instance)
        {
            if (!_states.TryGetValue(__instance, out var st) || !st.Remapped)
                return true;

            try
            {
                var serializer = __instance._messageSerializer;
                serializer?.UnregisterCallback<PlayerAvatarPacket>(LegacyAvatarUpdate);
                if (__instance._beatSaberMessageSerializer != null)
                {
                    __instance._beatSaberMessageSerializer.PacketProcessedHandler = null;
                }
            }
            catch
            {
            }

            st.Remapped = false;
            return false;
        }
    }
}
