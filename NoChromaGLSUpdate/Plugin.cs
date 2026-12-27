using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using IPA;
using IPALogger = IPA.Logging.Logger;

namespace NoChromaGLSUpdate
{
    [Plugin(RuntimeOptions.DynamicInit)]
    public class Plugin
    {
        private const string HarmonyId = "com.vortex85190.nochromasglsupdate";
        private static Harmony _harmony;
        internal static IPALogger Log { get; private set; }

        [Init]
        public Plugin(IPALogger logger)
        {
            Log = logger;
        }

        [OnEnable]
        public void OnEnable()
        {
            try
            {
                _harmony = new Harmony(HarmonyId);
                int patched = 0;

                // 1. ChromaGLS.Updates.AvailablePluginUpdate.Evaluate -> always return null
                var availType = AccessTools.TypeByName("ChromaGLS.Updates.AvailablePluginUpdate");
                var evalMethod = availType != null ? AccessTools.Method(availType, "Evaluate") : null;
                if (evalMethod != null)
                {
                    _harmony.Patch(evalMethod, prefix: new HarmonyMethod(typeof(Plugin), nameof(SkipAndReturnNull)));
                    patched++;
                }

                // 2. ChromaGLS.Updates.UpdateBannerPresenter.InitializeAsync -> return Task.CompletedTask
                var presenterType = AccessTools.TypeByName("ChromaGLS.Updates.UpdateBannerPresenter");
                var initAsync = presenterType != null ? AccessTools.Method(presenterType, "InitializeAsync") : null;
                if (initAsync != null)
                {
                    _harmony.Patch(initAsync, prefix: new HarmonyMethod(typeof(Plugin), nameof(SkipAndReturnCompletedTask)));
                    patched++;
                }

                // 3. ChromaGLS.Updates.UpdateMenuButton.InitializeBannerAsync -> return Task.CompletedTask
                var buttonType = AccessTools.TypeByName("ChromaGLS.Updates.UpdateMenuButton");
                var initBanner = buttonType != null ? AccessTools.Method(buttonType, "InitializeBannerAsync") : null;
                if (initBanner != null)
                {
                    _harmony.Patch(initBanner, prefix: new HarmonyMethod(typeof(Plugin), nameof(SkipAndReturnCompletedTask)));
                    patched++;
                }

                // 4. ChromaGLS.Updates.UpdateMenuButton.SetPanelVisible -> force false
                var setVisible = buttonType != null ? AccessTools.Method(buttonType, "SetPanelVisible") : null;
                if (setVisible != null)
                {
                    _harmony.Patch(setVisible, prefix: new HarmonyMethod(typeof(Plugin), nameof(ForceVisibleFalse)));
                    patched++;
                }

                Log?.Info($"NoChromaGLSUpdate actif ({patched} patch(es) ChromaGLS appliqué(s)).");
            }
            catch (Exception ex)
            {
                Log?.Error($"NoChromaGLSUpdate erreur d'initialisation : {ex}");
            }
        }

        [OnDisable]
        public void OnDisable()
        {
            _harmony?.UnpatchSelf();
            _harmony = null;
        }

        private static bool SkipAndReturnNull(ref object __result)
        {
            __result = null;
            return false;
        }

        private static bool SkipAndReturnCompletedTask(ref Task __result)
        {
            __result = Task.CompletedTask;
            return false;
        }

        private static void ForceVisibleFalse(ref bool __0)
        {
            __0 = false;
        }
    }
}
