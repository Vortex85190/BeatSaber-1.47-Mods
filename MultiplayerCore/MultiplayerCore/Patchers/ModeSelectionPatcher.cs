using SiraUtil.Affinity;

namespace MultiplayerCore.Patchers
{
    internal class ModeSelectionPatcher : IAffinity
    {
        private string _lastStatusUrl = string.Empty;

        private readonly INetworkConfig _networkConfig;
        private readonly NetworkConfigPatcher _networkConfigPatcher;

        internal ModeSelectionPatcher(
            INetworkConfig networkConfig,
            NetworkConfigPatcher networkConfigPatcher)
        {
            _networkConfig = networkConfig;
            _networkConfigPatcher = networkConfigPatcher;
        }

        private string CurrentStatusUrl => _networkConfigPatcher.MasterServerStatusUrl ?? _networkConfig.graphApiBaseUrl ?? string.Empty;

        [AffinityPrefix]
        [AffinityPatch(typeof(MultiplayerStatusModel), nameof(MultiplayerStatusModel.IsAvailabilityTaskValid))]
        private bool IsAvailabilityTaskValid(ref bool __result)
        {
            var current = CurrentStatusUrl;
            if (current == _lastStatusUrl)
                return true;
            _lastStatusUrl = current;
            __result = false;
            return false;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(QuickPlaySetupModel), nameof(QuickPlaySetupModel.IsQuickPlaySetupTaskValid))]
        private bool IsQuickplaySetupTaskValid(ref bool __result)
        {
            var current = CurrentStatusUrl;
            if (current == _lastStatusUrl)
                return true;
            _lastStatusUrl = current;
            __result = false;
            return false;
        }

        // If there is no availability data, assume that it's fine
        [AffinityPrefix]
        [AffinityPatch(typeof(MultiplayerUnavailableReasonMethods), nameof(MultiplayerUnavailableReasonMethods.TryGetMultiplayerUnavailableReason))]
        private bool GetMultiplayerUnavailableReason(MultiplayerStatusData? data, ref bool __result)
        {
            if (data != null)
                return true;
            __result = false;
            return false;
        }
    }
}
