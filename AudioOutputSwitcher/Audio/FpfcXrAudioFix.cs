using System;
using System.Reflection;
using AudioOutputSwitcher.Configuration;
using HarmonyLib;
using UnityEngine.XR.Management;

namespace AudioOutputSwitcher.Audio
{
    /// <summary>
    /// In FPFC mode, UnityOpenXR still connects to the Oculus OpenXR runtime (OVRServer_x64),
    /// reads XR_OCULUS_audio_device_guid, and forces Unity/FMOD audio directly onto
    /// "Casque (Oculus Virtual Audio Device)" — bypassing Windows' default & per-app audio routing.
    /// Skipping/deinitializing XR in FPFC lets Beat Saber use DevicelessVRHelper and standard Windows audio.
    /// </summary>
    internal static class FpfcXrAudioFix
    {
        private static Harmony? _harmony;

        private static bool ShouldBlockXr =>
            Plugin.IsFpfcMode &&
            PluginConfig.Instance.Enabled &&
            PluginConfig.Instance.DisableOpenXrInFpfc;

        public static void Install()
        {
            if (_harmony != null)
                return;

            try
            {
                _harmony = new Harmony("vortex.AudioOutputSwitcher.fpfcxr");
                var prefix = new HarmonyMethod(typeof(FpfcXrAudioFix), nameof(BlockXrPrefix));

                void TryPatch(Type type, string methodName)
                {
                    var m = AccessTools.Method(type, methodName);
                    if (m != null)
                    {
                        _harmony.Patch(m, prefix: prefix);
                    }
                }

                TryPatch(typeof(XRGeneralSettings), "AttemptInitializeXRSDKOnLoad");
                TryPatch(typeof(XRGeneralSettings), "AttemptStartXRSDKOnBeforeSplashScreen");
                TryPatch(typeof(XRGeneralSettings), "InitXRSDK");
                TryPatch(typeof(XRGeneralSettings), "StartXRSDK");
                TryPatch(typeof(XRManagerSettings), "InitializeLoaderSync");

                Plugin.Log.Info("FPFC anti-Oculus OpenXR audio patches installed.");
            }
            catch (Exception ex)
            {
                Plugin.Log.Warn($"Failed to install FPFC XR audio patches: {ex.Message}");
            }
        }

        public static void Uninstall()
        {
            try
            {
                _harmony?.UnpatchSelf();
                _harmony = null;
            }
            catch
            {
            }
        }

        public static bool DeinitializeXrIfLoaded()
        {
            if (!ShouldBlockXr)
                return false;

            try
            {
                var gs = XRGeneralSettings.Instance;
                var mgr = gs != null ? gs.Manager : null;
                if (mgr != null && mgr.activeLoader != null)
                {
                    string loaderName = mgr.activeLoader.name;
                    Plugin.Log.Info($"FPFC mode: deinitializing active XR loader '{loaderName}' so Oculus OpenXR does not hijack audio...");
                    try
                    {
                        mgr.StopSubsystems();
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.Debug($"StopSubsystems warning: {ex.Message}");
                    }

                    mgr.DeinitializeLoader();
                    Plugin.Log.Info($"FPFC mode: XR loader '{loaderName}' deinitialized.");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Warn($"DeinitializeXrIfLoaded warning: {ex.Message}");
            }

            return false;
        }

        private static bool BlockXrPrefix(MethodBase __originalMethod)
        {
            if (!ShouldBlockXr)
                return true;

            Plugin.Log.Debug($"FPFC mode: skipped {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} to keep Windows audio routing.");
            return false;
        }
    }
}
