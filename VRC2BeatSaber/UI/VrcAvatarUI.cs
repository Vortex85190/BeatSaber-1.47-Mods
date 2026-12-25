using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components.Settings;
using BeatSaberMarkupLanguage.GameplaySetup;
using BeatSaberMarkupLanguage.MenuButtons;
using BeatSaberMarkupLanguage.Settings;
using VRC2BeatSaber.Avatar;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Localization;
using Zenject;

namespace VRC2BeatSaber.UI
{
    /// <summary>
    /// Registers the dedicated Main Menu button ("VRC Avatar") opening the full multi-tab GUI,
    /// plus the quick Gameplay Setup tab and Mod Settings entry.
    /// </summary>
    public class VrcAvatarUI : IInitializable, IDisposable, INotifyPropertyChanged
    {
        private const string ResourcePath = "VRC2BeatSaber.UI.VrcAvatarTab.bsml";
        private const string TabName = "VRC Avatar";
        private const string NoneChoice = "(Aucun)";

        private readonly AvatarManager _manager;
        private readonly BSMLSettings _bsmlSettings;
        private readonly GameplaySetup _gameplaySetup;
        private readonly MenuButtons _menuButtons;
        private readonly MainFlowCoordinator _mainFlowCoordinator;
        private VrcAvatarFlowCoordinator _flowCoordinator;
        private VrcAvatarMainViewController _mainViewController;

        private MenuButton _menuButton;
        private string _quickFeedback = "";

        public event PropertyChangedEventHandler PropertyChanged;

        [UIComponent("quick-avatar-dropdown")]
        private DropDownListSetting _quickAvatarDropdown;

        [UIValue("AvatarChoices")]
        public List<object> AvatarChoices { get; private set; } = new List<object> { NoneChoice };

        public VrcAvatarUI(
            AvatarManager manager,
            BSMLSettings bsmlSettings,
            GameplaySetup gameplaySetup,
            MenuButtons menuButtons,
            MainFlowCoordinator mainFlowCoordinator)
        {
            _manager = manager;
            _bsmlSettings = bsmlSettings;
            _gameplaySetup = gameplaySetup;
            _menuButtons = menuButtons;
            _mainFlowCoordinator = mainFlowCoordinator;
        }

        public void Initialize()
        {
            RebuildChoices();
            _manager.OnAvatarChanged += HandleAvatarChanged;

            _menuButton = new MenuButton(
                "VRC Avatar",
                ModLocalization.T("menu_tooltip"),
                OpenMainMenu);
            _menuButtons.RegisterButton(_menuButton);

            _bsmlSettings.AddSettingsMenu(TabName, ResourcePath, this);
            _gameplaySetup.AddTab(TabName, ResourcePath, this);
        }

        public void Dispose()
        {
            _manager.OnAvatarChanged -= HandleAvatarChanged;

            if (_menuButton != null)
                _menuButtons.UnregisterButton(_menuButton);

            _bsmlSettings.RemoveSettingsMenu(this);
            _gameplaySetup.RemoveTab(TabName);
        }

        private void OpenMainMenu()
        {
            if (_mainFlowCoordinator == null) return;

            if (_mainViewController == null)
            {
                _mainViewController = BeatSaberUI.CreateViewController<VrcAvatarMainViewController>();
                _mainViewController.Setup(_manager);
            }
            if (_flowCoordinator == null)
            {
                _flowCoordinator = BeatSaberUI.CreateFlowCoordinator<VrcAvatarFlowCoordinator>();
                _flowCoordinator.Setup(_mainFlowCoordinator, _mainViewController);
            }

            _mainFlowCoordinator.PresentFlowCoordinator(_flowCoordinator);
        }

        private void HandleAvatarChanged()
        {
            RebuildChoices();
            Notify(nameof(Enabled));
            Notify(nameof(SelectedAvatar));
            Notify(nameof(StatusText));
        }

        private void RebuildChoices()
        {
            var list = new List<object> { NoneChoice };
            foreach (var a in _manager.AvailableAvatars)
                list.Add(a.DisplayName);
            AvatarChoices = list;
            Notify(nameof(AvatarChoices));
            if (_quickAvatarDropdown != null)
            {
                _quickAvatarDropdown.Values = AvatarChoices;
                _quickAvatarDropdown.UpdateChoices();
                _quickAvatarDropdown.Value = SelectedAvatar;
            }
        }

        [UIAction("ReloadAvatars")]
        public void ReloadAvatars()
        {
            _manager.ReloadCurrentAvatar();
            RebuildChoices();
            Notify(nameof(SelectedAvatar));
            Notify(nameof(StatusText));
        }

        [UIAction("#post-parse")]
        private void OnPostParse()
        {
            if (_quickAvatarDropdown != null && _quickAvatarDropdown.transform.root != null)
            {
                var parent = _quickAvatarDropdown.transform.parent?.parent ?? _quickAvatarDropdown.transform.parent;
                if (parent != null) ModLocalization.LocalizeHierarchy(parent);
            }
        }

        [UIAction("CalibrateTPose")]
        public void CalibrateTPose()
        {
            var ik = _manager.CurrentAvatar?.IKController;
            if (ik != null)
            {
                ik.StartTimedUnifiedTPoseCalibration(4f);
                _quickFeedback = ModLocalization.T("quick_countdown");
            }
            else _quickFeedback = ModLocalization.T("no_avatar");
            Notify(nameof(StatusText));
        }

        [UIValue("StatusText")]
        public string StatusText
        {
            get
            {
                if (!string.IsNullOrEmpty(_quickFeedback)) return _quickFeedback;
                var cur = _manager.CurrentAvatar;
                if (cur == null) return ModLocalization.Fmt("avatars_found_fmt", _manager.AvailableAvatars.Count);
                return $"{cur.Manifest.avatarName} ({cur.PhysBones?.ActiveChainCount ?? 0} PhysBones)";
            }
        }

        [UIValue("SelectedAvatar")]
        public string SelectedAvatar
        {
            get => _manager.CurrentAvatar?.Entry?.DisplayName ?? NoneChoice;
            set
            {
                if (string.IsNullOrEmpty(value) || value == NoneChoice)
                {
                    _manager.SelectAvatar(null);
                    return;
                }
                var match = _manager.AvailableAvatars.FirstOrDefault(
                    a => a.DisplayName.Equals(value, StringComparison.OrdinalIgnoreCase));
                _manager.SelectAvatar(match);
            }
        }

        [UIValue("Enabled")]
        public bool Enabled
        {
            get => PluginConfig.Instance.Enabled;
            set => _manager.SetEnabled(value);
        }

        [UIValue("VisibleInVR")]
        public bool VisibleInVR
        {
            get => PluginConfig.Instance.VisibleInVR;
            set { PluginConfig.Instance.VisibleInVR = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableLipSync")]
        public bool EnableLipSync
        {
            get => PluginConfig.Instance.EnableLipSync;
            set
            {
                PluginConfig.Instance.EnableLipSync = value;
                PluginConfig.Instance.Changed();
                _manager.RefreshMicrophone();
            }
        }

        [UIValue("EnablePhysBones")]
        public bool EnablePhysBones
        {
            get => PluginConfig.Instance.EnablePhysBones;
            set { PluginConfig.Instance.EnablePhysBones = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("AutoToggleCustomAvatars")]
        public bool AutoToggleCustomAvatars
        {
            get => PluginConfig.Instance.AutoToggleCustomAvatars;
            set { PluginConfig.Instance.AutoToggleCustomAvatars = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HideHeadInFirstPerson")]
        public bool HideHeadInFirstPerson
        {
            get => PluginConfig.Instance.HideHeadInFirstPerson;
            set { PluginConfig.Instance.HideHeadInFirstPerson = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("ShowMenuMirrorPreview")]
        public bool ShowMenuMirrorPreview
        {
            get => PluginConfig.Instance.ShowMenuMirrorPreview;
            set
            {
                PluginConfig.Instance.ShowMenuMirrorPreview = value;
                PluginConfig.Instance.Changed();
                _manager.SyncMirrorPreference();
            }
        }

        private void Notify([CallerMemberName] string propName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
