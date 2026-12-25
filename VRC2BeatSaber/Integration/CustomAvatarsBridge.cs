using System;
using System.Reflection;
using System.Threading.Tasks;
using VRC2BeatSaber.Configuration;
using Zenject;
using Logger = IPA.Logging.Logger;

namespace VRC2BeatSaber.Integration
{
    /// <summary>
    /// Bidirectional reflection-based bridge with CustomAvatars (CustomAvatar.dll).
    /// - When VRC2BeatSaber is activated -> automatically disables/unloads the active CustomAvatar.
    /// - When VRC2BeatSaber is deactivated -> restores CustomAvatars.
    /// - When the user picks an avatar inside CustomAvatars -> automatically disables VRC2BeatSaber.
    /// Zero hard compile-time dependency on CustomAvatar.dll (works whether installed or not).
    /// </summary>
    public class CustomAvatarsBridge : IInitializable, IDisposable
    {
        private readonly Logger _log;
        private readonly DiContainer _container;

        private object _customAvatarManager;
        private PropertyInfo _currentSpawnedProp;
        private MethodInfo _switchToAvatarMethod;
        private MethodInfo _loadFromSettingsMethod;
        private EventInfo _avatarChangedEvent;
        private Delegate _avatarChangedHandler;

        private bool _suppressCustomEvent;
        private bool _weDisabledCustomAvatar;
        private string _rememberedCustomAvatarFile;

        public bool IsCustomAvatarsInstalled => _customAvatarManager != null;

        public event Action OnExternalCustomAvatarActivated;

        public CustomAvatarsBridge(Logger log, DiContainer container)
        {
            _log = log;
            _container = container;
        }

        public void Initialize()
        {
            try
            {
                Type mgrType = Type.GetType("CustomAvatar.Player.PlayerAvatarManager, CustomAvatar");
                if (mgrType == null) return;

                _customAvatarManager = _container.TryResolve(mgrType);
                if (_customAvatarManager == null) return;

                _currentSpawnedProp = mgrType.GetProperty("currentlySpawnedAvatar", BindingFlags.Public | BindingFlags.Instance);
                _switchToAvatarMethod = mgrType.GetMethod("SwitchToAvatarAsync", new[] { typeof(string), typeof(IProgress<float>) });
                _loadFromSettingsMethod = mgrType.GetMethod("LoadAvatarFromSettingsAsync", Type.EmptyTypes);
                _avatarChangedEvent = mgrType.GetEvent("avatarChanged", BindingFlags.Public | BindingFlags.Instance);

                if (_avatarChangedEvent != null)
                {
                    Type handlerType = _avatarChangedEvent.EventHandlerType;
                    Type argType = handlerType.GetGenericArguments()[0];
                    MethodInfo genericMethod = typeof(CustomAvatarsBridge)
                        .GetMethod(nameof(HandleCustomAvatarChangedGeneric), BindingFlags.NonPublic | BindingFlags.Instance)
                        .MakeGenericMethod(argType);
                    _avatarChangedHandler = Delegate.CreateDelegate(handlerType, this, genericMethod);
                    _avatarChangedEvent.AddEventHandler(_customAvatarManager, _avatarChangedHandler);
                }

                _log.Info("Pont bidirectionnel CustomAvatars activé.");
            }
            catch (Exception ex)
            {
                _log.Warn($"Pont CustomAvatars désactivé (non critique) : {ex.Message}");
                _customAvatarManager = null;
            }
        }

        public void OnVrcAvatarStateChanged(bool vrcActive)
        {
            if (_customAvatarManager == null) return;
            var cfg = PluginConfig.Instance;
            if (cfg != null && !cfg.AutoToggleCustomAvatars) return;

            if (vrcActive)
            {
                DisableCustomAvatarIfLoaded();
            }
            else if (_weDisabledCustomAvatar)
            {
                RestoreCustomAvatar();
            }
        }

        private void DisableCustomAvatarIfLoaded()
        {
            try
            {
                object spawned = _currentSpawnedProp?.GetValue(_customAvatarManager);
                if (spawned == null) return;

                // Try remembering its file path so we can restore it cleanly later
                _rememberedCustomAvatarFile = TryExtractCustomAvatarFileName(spawned);

                if (_switchToAvatarMethod != null)
                {
                    _suppressCustomEvent = true;
                    _weDisabledCustomAvatar = true;
                    _log.Info("VRC2BeatSaber activé → désactivation automatique de CustomAvatars.");
                    var task = _switchToAvatarMethod.Invoke(_customAvatarManager, new object[] { null, null }) as Task;
                    task?.ContinueWith(_ => _suppressCustomEvent = false);
                }
            }
            catch (Exception ex)
            {
                _suppressCustomEvent = false;
                _log.Warn($"Impossible de désactiver CustomAvatars : {ex.Message}");
            }
        }

        private void RestoreCustomAvatar()
        {
            try
            {
                _weDisabledCustomAvatar = false;
                _suppressCustomEvent = true;

                if (!string.IsNullOrEmpty(_rememberedCustomAvatarFile) && _switchToAvatarMethod != null)
                {
                    _log.Info($"VRC2BeatSaber désactivé → réactivation de CustomAvatars ({_rememberedCustomAvatarFile}).");
                    var task = _switchToAvatarMethod.Invoke(_customAvatarManager, new object[] { _rememberedCustomAvatarFile, null }) as Task;
                    task?.ContinueWith(_ => _suppressCustomEvent = false);
                }
                else if (_loadFromSettingsMethod != null)
                {
                    _log.Info("VRC2BeatSaber désactivé → rechargement de CustomAvatars depuis ses réglages.");
                    var task = _loadFromSettingsMethod.Invoke(_customAvatarManager, null) as Task;
                    task?.ContinueWith(_ => _suppressCustomEvent = false);
                }
                else
                {
                    _suppressCustomEvent = false;
                }
            }
            catch (Exception ex)
            {
                _suppressCustomEvent = false;
                _log.Warn($"Impossible de réactiver CustomAvatars : {ex.Message}");
            }
        }

        private void HandleCustomAvatarChangedGeneric<T>(T spawnedAvatar)
        {
            if (_suppressCustomEvent) return;
            var cfg = PluginConfig.Instance;
            if (cfg == null || !cfg.AutoToggleCustomAvatars) return;

            if (spawnedAvatar != null)
            {
                _rememberedCustomAvatarFile = TryExtractCustomAvatarFileName(spawnedAvatar);
                if (cfg.Enabled)
                {
                    _log.Info("Avatar choisi dans CustomAvatars → désactivation automatique de VRC2BeatSaber.");
                    _weDisabledCustomAvatar = false;
                    OnExternalCustomAvatarActivated?.Invoke();
                }
            }
        }

        private static string TryExtractCustomAvatarFileName(object spawnedAvatar)
        {
            try
            {
                var prefabProp = spawnedAvatar.GetType().GetProperty("prefab", BindingFlags.Public | BindingFlags.Instance);
                object prefab = prefabProp?.GetValue(spawnedAvatar);
                if (prefab == null) return null;
                var fullPathProp = prefab.GetType().GetProperty("fullPath", BindingFlags.Public | BindingFlags.Instance);
                string fullPath = fullPathProp?.GetValue(prefab) as string;
                return string.IsNullOrEmpty(fullPath) ? null : System.IO.Path.GetFileName(fullPath);
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (_customAvatarManager != null && _avatarChangedEvent != null && _avatarChangedHandler != null)
            {
                try
                {
                    _avatarChangedEvent.RemoveEventHandler(_customAvatarManager, _avatarChangedHandler);
                }
                catch { /* ignore */ }
            }
        }
    }
}
