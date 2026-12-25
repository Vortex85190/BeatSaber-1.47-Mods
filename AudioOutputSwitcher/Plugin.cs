using System;
using System.Linq;
using AudioOutputSwitcher.Audio;
using AudioOutputSwitcher.Configuration;
using AudioOutputSwitcher.UI;
using IPA;
using IPA.Config;
using IPA.Config.Stores;
using SiraUtil.Zenject;
using UnityEngine;
using UnityEngine.XR.Management;
using IPALogger = IPA.Logging.Logger;

namespace AudioOutputSwitcher
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public class Plugin
    {
        internal static IPALogger Log { get; private set; } = null!;
        internal static bool IsFpfcMode { get; private set; }
        internal static string LastStatusMessage { get; private set; } = "Prêt.";

        [Init]
        public Plugin(IPALogger logger, Config conf, Zenjector zenjector)
        {
            Log = logger;
            PluginConfig.Instance = conf.Generated<PluginConfig>();
            IsFpfcMode = DetectFpfcFromArgs();
            Log.Info($"AudioOutputSwitcher initialized (Mode={(IsFpfcMode ? "FPFC" : "VR")})");

            if (IsFpfcMode && PluginConfig.Instance.Enabled && PluginConfig.Instance.DisableOpenXrInFpfc)
            {
                FpfcXrAudioFix.Install();
                FpfcXrAudioFix.DeinitializeXrIfLoaded();
            }

            zenjector.Install(Location.Menu, container =>
            {
                container.BindInterfacesTo<SettingsHost>().AsSingle();
            });
        }

        [OnStart]
        public void OnApplicationStart()
        {
            if (IsFpfcMode && PluginConfig.Instance.Enabled && PluginConfig.Instance.DisableOpenXrInFpfc)
            {
                if (FpfcXrAudioFix.DeinitializeXrIfLoaded())
                {
                    ResetUnityAudio();
                }
            }
        }

        [OnExit]
        public void OnApplicationQuit()
        {
            FpfcXrAudioFix.Uninstall();
        }

        private static bool DetectFpfcFromArgs()
        {
            try
            {
                return Environment.GetCommandLineArgs().Any(arg =>
                    arg.Equals("fpfc", StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("--fpfc", StringComparison.OrdinalIgnoreCase) ||
                    arg.Equals("-fpfc", StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return false;
            }
        }

        internal static void RefreshEffectiveMode()
        {
            if (DetectFpfcFromArgs())
            {
                IsFpfcMode = true;
                return;
            }

            try
            {
                var gs = XRGeneralSettings.Instance;
                var mgr = gs != null ? gs.Manager : null;
                if (mgr != null && mgr.activeLoader == null)
                {
                    IsFpfcMode = true;
                }
            }
            catch
            {
            }
        }

        internal static void ApplyForCurrentMode(bool allowUnityReset, bool isStartup = false)
        {
            RefreshEffectiveMode();
            bool xrDeinitialized = false;
            if (IsFpfcMode && PluginConfig.Instance.DisableOpenXrInFpfc)
            {
                xrDeinitialized = FpfcXrAudioFix.DeinitializeXrIfLoaded();
            }

            string targetName = IsFpfcMode
                ? PluginConfig.Instance.FpfcDeviceName
                : PluginConfig.Instance.VrDeviceName;

            string modeStr = IsFpfcMode ? "FPFC" : "VR";

            if (string.IsNullOrWhiteSpace(targetName) ||
                string.Equals(targetName, PluginConfig.WindowsDefaultOption, StringComparison.OrdinalIgnoreCase))
            {
                // In VR mode on startup with "Windows Default", leave Oculus/OpenXR audio untouched
                // so AudioSettings.Reset() does not drop the headset's XR_OCULUS_audio_device_guid route.
                if (isStartup && !IsFpfcMode)
                {
                    LastStatusMessage = "[VR] Sortie : Par défaut Windows (natif VR conservé)";
                    Log.Info(LastStatusMessage);
                    return;
                }

                if (WindowsAudioRouter.TrySetBeatSaberOutputDevice(null, out string err))
                {
                    LastStatusMessage = $"[{modeStr}] Sortie : Par défaut Windows";
                    Log.Info(LastStatusMessage);
                    if (allowUnityReset || xrDeinitialized)
                        ResetUnityAudio();
                }
                else
                {
                    LastStatusMessage = $"Erreur routage audio : {err}";
                    Log.Warn(LastStatusMessage);
                    if (xrDeinitialized)
                        ResetUnityAudio();
                }

                return;
            }

            var devices = WindowsAudioRouter.GetActivePlaybackDevices();
            var match = devices.FirstOrDefault(d =>
                string.Equals(d.FriendlyName, targetName, StringComparison.OrdinalIgnoreCase))
                ?? devices.FirstOrDefault(d =>
                    d.FriendlyName.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0);

            if (match == null)
            {
                LastStatusMessage = $"[{modeStr}] Périphérique introuvable : {targetName}";
                Log.Warn(LastStatusMessage);
                return;
            }

            if (WindowsAudioRouter.TrySetBeatSaberOutputDevice(match.Id, out string routeErr))
            {
                LastStatusMessage = $"[{modeStr}] Sortie : {match.FriendlyName}";
                Log.Info(LastStatusMessage);
                if (allowUnityReset || xrDeinitialized)
                    ResetUnityAudio();
            }
            else
            {
                LastStatusMessage = $"Erreur routage audio : {routeErr}";
                Log.Warn(LastStatusMessage);
                if (xrDeinitialized)
                    ResetUnityAudio();
            }
        }

        private static void ResetUnityAudio()
        {
            try
            {
                var cfg = AudioSettings.GetConfiguration();
                AudioSettings.Reset(cfg);
                Log.Debug("Unity AudioSettings.Reset() applied.");
            }
            catch (Exception ex)
            {
                Log.Warn($"AudioSettings.Reset failed: {ex.Message}");
            }
        }
    }
}
