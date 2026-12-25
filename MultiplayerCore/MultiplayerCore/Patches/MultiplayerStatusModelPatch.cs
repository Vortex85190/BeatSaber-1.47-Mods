using HarmonyLib;
using MultiplayerCore.Models;
using MultiplayerCore.Patchers;
using Newtonsoft.Json;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace MultiplayerCore.Patches
{
    [HarmonyPatch]
    internal class MultiplayerStatusModelPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MultiplayerStatusModel), nameof(MultiplayerStatusModel.GetMultiplayerStatusAsyncInternal))]
        private static bool PrefixGetMultiplayerStatusAsyncInternal(MultiplayerStatusModel __instance, ref Task<MultiplayerStatusData?> __result)
        {
            var statusUrl = NetworkConfigPatcher.Instance?.MasterServerStatusUrl;
            if (string.IsNullOrEmpty(statusUrl))
                return true;

            __result = FetchCustomStatusAsync(__instance._client, statusUrl!);
            return false;
        }

        private static async Task<MultiplayerStatusData?> FetchCustomStatusAsync(HttpClient client, string statusUrl)
        {
            try
            {
                Plugin.Logger.Debug($"Fetching custom multiplayer status from '{statusUrl}'...");
                var json = await client.GetStringAsync(statusUrl).ConfigureAwait(false);
                var data = JsonConvert.DeserializeObject<MpStatusData>(json);
                if (data == null)
                    Plugin.Logger.Warn($"Custom multiplayer status from '{statusUrl}' deserialized to null.");
                return data;
            }
            catch (Exception ex)
            {
                Plugin.Logger.Error($"Failed to fetch custom multiplayer status from '{statusUrl}': {ex.Message}");
                Plugin.Logger.Debug(ex);
                return null;
            }
        }
    }
}
