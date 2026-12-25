using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Integration;
using VRC2BeatSaber.UI;
using Zenject;
using Logger = IPA.Logging.Logger;

namespace VRC2BeatSaber.Avatar
{
    public class AvatarManager : IInitializable, IDisposable
    {
        private readonly Logger _log;
        private readonly AvatarLoader _loader;
        private readonly CustomAvatarsBridge _customAvatarsBridge;

        public List<AvatarEntry> AvailableAvatars { get; private set; } = new List<AvatarEntry>();
        public LoadedAvatarInstance CurrentAvatar { get; private set; }

        public VrcAvatarMirror Mirror { get; private set; }
        public VrcAvatarMiniaturePreview MiniaturePreview { get; private set; }
        private GameObject _menuVisualsHost;

        public event Action OnAvatarChanged;

        private PlayerTransforms _activePlayerTransforms;
        private SaberManager _activeSaberManager;
        private Transform _activeMenuHead;
        private Transform _activeMenuLeft;
        private Transform _activeMenuRight;

        public AvatarManager(Logger log, AvatarLoader loader, [InjectOptional] CustomAvatarsBridge customAvatarsBridge)
        {
            _log = log;
            _loader = loader;
            _customAvatarsBridge = customAvatarsBridge;
        }

        public void Initialize()
        {
            EnsureMenuVisuals();

            if (_customAvatarsBridge != null)
            {
                _customAvatarsBridge.OnExternalCustomAvatarActivated += HandleExternalCustomAvatarActivated;
            }

            RefreshAvatarList();
            var cfg = PluginConfig.Instance;
            if (cfg != null && cfg.Enabled && AvailableAvatars.Count > 0)
            {
                var target = AvailableAvatars.FirstOrDefault(
                    a => a.FileName.Equals(cfg.SelectedAvatarFile, StringComparison.OrdinalIgnoreCase))
                    ?? AvailableAvatars[0];
                SelectAvatar(target);
            }
        }

        private void EnsureMenuVisuals()
        {
            if (_menuVisualsHost != null) return;
            _menuVisualsHost = new GameObject("[VRC2BS] MenuVisuals");
            UnityEngine.Object.DontDestroyOnLoad(_menuVisualsHost);
            Mirror = _menuVisualsHost.AddComponent<VrcAvatarMirror>();
            MiniaturePreview = _menuVisualsHost.AddComponent<VrcAvatarMiniaturePreview>();
        }

        public void SetModMenuOpen(bool open)
        {
            EnsureMenuVisuals();
            Mirror.SetAvatarTarget(CurrentAvatar?.RootObject?.transform);
            Mirror.SetKeepInMainMenu(PluginConfig.Instance != null && PluginConfig.Instance.ShowMenuMirrorPreview);
            Mirror.SetMenuOpen(open);
            MiniaturePreview.SetMenuOpen(open, CurrentAvatar);
        }

        public void SyncMirrorPreference()
        {
            EnsureMenuVisuals();
            Mirror.SetAvatarTarget(CurrentAvatar?.RootObject?.transform);
            Mirror.SetKeepInMainMenu(PluginConfig.Instance != null && PluginConfig.Instance.ShowMenuMirrorPreview);
        }

        private void HandleExternalCustomAvatarActivated()
        {
            var cfg = PluginConfig.Instance;
            if (cfg != null && cfg.Enabled)
            {
                cfg.Enabled = false;
                cfg.Changed();
                OnAvatarChanged?.Invoke();
            }
        }

        public void SetEnabled(bool enabled)
        {
            var cfg = PluginConfig.Instance;
            if (cfg != null)
            {
                cfg.Enabled = enabled;
                cfg.Changed();
            }

            if (enabled && CurrentAvatar == null && AvailableAvatars.Count > 0)
            {
                var target = AvailableAvatars.FirstOrDefault(
                    a => a.FileName.Equals(cfg?.SelectedAvatarFile ?? "", StringComparison.OrdinalIgnoreCase))
                    ?? AvailableAvatars[0];
                SelectAvatar(target);
                return;
            }

            _customAvatarsBridge?.OnVrcAvatarStateChanged(enabled && CurrentAvatar != null);
            OnAvatarChanged?.Invoke();
        }

        public void RefreshMicrophone()
        {
            CurrentAvatar?.LipSync?.RefreshMicrophone();
        }

        public void RefreshAvatarList()
        {
            AvailableAvatars = _loader.DiscoverAvatars();
            _log.Info($"VRC2BeatSaber : {AvailableAvatars.Count} avatar(s) .vrcbs trouvé(s) dans {_loader.PrimaryAvatarsFolder}");
        }

        public void SelectAvatar(AvatarEntry entry)
        {
            UnloadCurrent();
            if (entry == null)
            {
                if (PluginConfig.Instance != null)
                {
                    PluginConfig.Instance.SelectedAvatarFile = "";
                    PluginConfig.Instance.Changed();
                }
                _customAvatarsBridge?.OnVrcAvatarStateChanged(false);
                OnAvatarChanged?.Invoke();
                return;
            }

            CurrentAvatar = _loader.LoadAvatar(entry);
            if (CurrentAvatar != null)
            {
                if (PluginConfig.Instance != null)
                {
                    var cfg = PluginConfig.Instance;
                    bool avatarChanged = !entry.FileName.Equals(cfg.FeaturesConfiguredAvatar ?? "", StringComparison.OrdinalIgnoreCase);
                    cfg.SelectedAvatarFile = entry.FileName;
                    if (avatarChanged)
                    {
                        cfg.AvatarHasTail = CurrentAvatar.PhysBones != null && CurrentAvatar.PhysBones.HasTailChain;
                        cfg.AvatarHasWings = CurrentAvatar.PhysBones != null && CurrentAvatar.PhysBones.HasWingChains;
                        cfg.FeaturesConfiguredAvatar = entry.FileName;
                    }
                    cfg.Changed();
                }
                ApplyActiveBinding();
                _customAvatarsBridge?.OnVrcAvatarStateChanged(PluginConfig.Instance == null || PluginConfig.Instance.Enabled);
            }
            if (Mirror != null)
            {
                Mirror.SetAvatarTarget(CurrentAvatar?.RootObject?.transform);
                Mirror.SetKeepInMainMenu(PluginConfig.Instance != null && PluginConfig.Instance.ShowMenuMirrorPreview);
            }
            MiniaturePreview?.RefreshPreview(CurrentAvatar, forceRebuild: true);
            OnAvatarChanged?.Invoke();
        }

        public void ReloadCurrentAvatar()
        {
            string prevFile = CurrentAvatar?.Entry?.FileName ?? PluginConfig.Instance?.SelectedAvatarFile ?? "";
            RefreshAvatarList();
            var match = AvailableAvatars.FirstOrDefault(
                a => a.FileName.Equals(prevFile, StringComparison.OrdinalIgnoreCase))
                ?? AvailableAvatars.FirstOrDefault();
            SelectAvatar(match);
        }

        public void NotifyVisualConfigChanged()
        {
            CurrentAvatar?.IKController?.ApplyVisualSettings();
        }

        public void NotifyQualityConfigChanged()
        {
            string q = PluginConfig.Instance?.AvatarQuality ?? "Haute";
            CurrentAvatar?.IKController?.ApplyQualitySettings();
            CurrentAvatar?.PhysBones?.SetQualityPreset(q);
            Mirror?.ApplyQuality(q);
        }

        public void BindMenuScene(Transform head, Transform leftHand, Transform rightHand)
        {
            _activePlayerTransforms = null;
            _activeSaberManager = null;
            _activeMenuHead = head;
            _activeMenuLeft = leftHand;
            _activeMenuRight = rightHand;
            ApplyActiveBinding();
        }

        public void UnbindMenuScene()
        {
            _activeMenuHead = null;
            _activeMenuLeft = null;
            _activeMenuRight = null;
            if (_activePlayerTransforms == null)
                CurrentAvatar?.IKController?.ClearBindings();
        }

        public void BindGameplayScene(PlayerTransforms playerTransforms, SaberManager saberManager = null)
        {
            _activePlayerTransforms = playerTransforms;
            _activeSaberManager = saberManager;
            Mirror?.ForceHideForGameplay();
            MiniaturePreview?.ForceHideForGameplay();
            ApplyActiveBinding();
        }

        public void UnbindGameplayScene()
        {
            _activePlayerTransforms = null;
            _activeSaberManager = null;
            SyncMirrorPreference();
            ApplyActiveBinding();
        }

        private void ApplyActiveBinding()
        {
            var ik = CurrentAvatar?.IKController;
            if (ik == null) return;

            if (_activePlayerTransforms != null)
            {
                ik.BindGameplay(_activePlayerTransforms, _activeSaberManager);
            }
            else if (_activeMenuHead != null)
            {
                ik.BindMenu(_activeMenuHead, _activeMenuLeft, _activeMenuRight);
            }
            else
            {
                ik.ClearBindings();
            }
        }

        private void UnloadCurrent()
        {
            // Clear miniature preview BEFORE AssetBundle.Unload(true) so its meshes/materials
            // are never left dangling or invisible after "Recharger la liste"!
            MiniaturePreview?.ClearPreview();
            if (CurrentAvatar != null)
            {
                CurrentAvatar.Dispose();
                CurrentAvatar = null;
            }
        }

        public void Dispose()
        {
            if (_customAvatarsBridge != null)
            {
                _customAvatarsBridge.OnExternalCustomAvatarActivated -= HandleExternalCustomAvatarActivated;
            }
            UnloadCurrent();
            if (_menuVisualsHost != null)
            {
                UnityEngine.Object.Destroy(_menuVisualsHost);
                _menuVisualsHost = null;
            }
        }
    }

    /// <summary>
    /// Binds MenuPlayerController head & hand transforms in the Beat Saber main menu.
    /// Uses reflection-safe lookup on MenuPlayerController to remain compatible across BS 1.40.8 -> 1.47.0.
    /// </summary>
    public class MenuAvatarBinder : IInitializable, IDisposable
    {
        private readonly AvatarManager _manager;
        private readonly MenuPlayerController _menuPlayer;

        public MenuAvatarBinder(AvatarManager manager, [InjectOptional] MenuPlayerController menuPlayer)
        {
            _manager = manager;
            _menuPlayer = menuPlayer;
        }

        public void Initialize()
        {
            Transform head = null;
            Transform left = null;
            Transform right = null;

            if (_menuPlayer != null)
            {
                head = TryReadTransform(_menuPlayer, "headTransform")
                    ?? TryReadTransform(_menuPlayer, "headPos")
                    ?? Camera.main?.transform;
                left = TryReadControllerTransform(_menuPlayer, "leftController");
                right = TryReadControllerTransform(_menuPlayer, "rightController");
            }
            else if (Camera.main != null)
            {
                head = Camera.main.transform;
            }

            _manager.BindMenuScene(head, left, right);
        }

        public void Dispose()
        {
            _manager.UnbindMenuScene();
        }

        private static Transform TryReadTransform(object obj, string propOrField)
        {
            var t = obj.GetType();
            var p = t.GetProperty(propOrField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && typeof(Transform).IsAssignableFrom(p.PropertyType))
                return p.GetValue(obj) as Transform;
            var f = t.GetField("_" + propOrField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? t.GetField(propOrField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && typeof(Transform).IsAssignableFrom(f.FieldType))
                return f.GetValue(obj) as Transform;
            return null;
        }

        private static Transform TryReadControllerTransform(object obj, string name)
        {
            var t = obj.GetType();
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.GetValue(obj) is Component cp)
                return cp.transform;
            var f = t.GetField("_" + name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.GetValue(obj) is Component cf)
                return cf.transform;
            return null;
        }
    }

    /// <summary>
    /// Binds PlayerTransforms & SaberManager during Beat Saber gameplay scenes so hands
    /// align directly to the live in-game Beat Saber saber handles.
    /// </summary>
    public class PlayerAvatarBinder : IInitializable, IDisposable
    {
        private readonly AvatarManager _manager;
        private readonly PlayerTransforms _playerTransforms;
        private readonly SaberManager _saberManager;

        public PlayerAvatarBinder(
            AvatarManager manager,
            [InjectOptional] PlayerTransforms playerTransforms,
            [InjectOptional] SaberManager saberManager)
        {
            _manager = manager;
            _playerTransforms = playerTransforms;
            _saberManager = saberManager;
        }

        public void Initialize()
        {
            _manager.BindGameplayScene(_playerTransforms, _saberManager);
        }

        public void Dispose()
        {
            _manager.UnbindGameplayScene();
        }
    }
}
