using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components.Settings;
using BeatSaberMarkupLanguage.ViewControllers;
using UnityEngine;
using UnityEngine.UI;
using VRC2BeatSaber.Avatar;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Localization;
using Zenject;

namespace VRC2BeatSaber.UI
{
    [ViewDefinition("VRC2BeatSaber.UI.VrcAvatarMainView.bsml")]
    public class VrcAvatarMainViewController : BSMLAutomaticViewController
    {
        private const string NoneChoice = "(Aucun)";
        private const string DefaultMicChoice = "(Micro par défaut)";

        private AvatarManager _manager;
        private string _calibrationFeedback = "Debout pour la taille, ou bras écartés en T pour l'envergure.";
        private float _uiRefreshTimer;

        [UIComponent("avatar-dropdown")]
        private DropDownListSetting _avatarDropdown;

        [UIComponent("mic-dropdown")]
        private DropDownListSetting _micDropdown;

        // Direct row GameObjects in Tab 4 for Tail & Wings (auto-hidden when disabled / absent on avatar!)
        [UIObject("tail-floor-row")] private GameObject _tailFloorRow = null;
        [UIObject("tail-header-row")] private GameObject _tailHeaderRow = null;
        [UIObject("tail-pitch-row")] private GameObject _tailPitchRow = null;
        [UIObject("tail-yaw-row")] private GameObject _tailYawRow = null;
        [UIObject("tail-wag-row")] private GameObject _tailWagRow = null;
        [UIObject("tail-wagspeed-row")] private GameObject _tailWagSpeedRow = null;
        [UIObject("tail-wagamp-row")] private GameObject _tailWagAmpRow = null;
        [UIObject("tail-wagvert-row")] private GameObject _tailWagVertRow = null;

        [UIObject("wing-header-row")] private GameObject _wingHeaderRow = null;
        [UIObject("wing-fold-row")] private GameObject _wingFoldRow = null;
        [UIObject("wing-pitch-row")] private GameObject _wingPitchRow = null;
        [UIObject("wing-flap-row")] private GameObject _wingFlapRow = null;
        [UIObject("wing-flapspeed-row")] private GameObject _wingFlapSpeedRow = null;
        [UIObject("wing-flapamp-row")] private GameObject _wingFlapAmpRow = null;

        [UIValue("AvatarChoices")]
        public List<object> AvatarChoices { get; private set; } = new List<object> { NoneChoice };

        [UIValue("CalibrationModes")]
        public List<object> CalibrationModes { get; } = new List<object> { "Auto", "Manuel" };

        [UIValue("QualityPresets")]
        public List<object> QualityPresets { get; } = new List<object> { "Basse", "Moyenne", "Haute", "Ultra" };

        [UIValue("LanguageChoices")]
        public List<object> LanguageChoices => ModLocalization.LanguageChoices;

        [UIValue("Language")]
        public string Language
        {
            get => string.IsNullOrEmpty(PluginConfig.Instance.Language) ? "Auto" : PluginConfig.Instance.Language;
            set
            {
                PluginConfig.Instance.Language = string.IsNullOrEmpty(value) ? "Auto" : value;
                PluginConfig.Instance.Changed();
                ModLocalization.LocalizeHierarchy(transform);
                RefreshAllBindings();
            }
        }

        [UIValue("MicrophoneChoices")]
        public List<object> MicrophoneChoices { get; private set; } = new List<object> { DefaultMicChoice };

        public void Setup(AvatarManager manager)
        {
            _manager = manager;
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            if (_manager != null)
            {
                _manager.OnAvatarChanged += HandleAvatarChanged;
                _manager.SetModMenuOpen(true);
            }
            RebuildAvatarChoices();
            RebuildMicrophones();
            ModLocalization.LocalizeHierarchy(transform);
            RefreshAllBindings();
            UpdateTailAndWingSectionVisibility();
        }

        [UIAction("#post-parse")]
        private void OnPostParse()
        {
            ModLocalization.LocalizeHierarchy(transform);
            UpdateTailAndWingSectionVisibility();
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            if (_manager != null)
            {
                _manager.OnAvatarChanged -= HandleAvatarChanged;
                _manager.SetModMenuOpen(false);
            }
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        private void Update()
        {
            _uiRefreshTimer += Time.unscaledDeltaTime;
            if (_uiRefreshTimer >= 0.1f)
            {
                _uiRefreshTimer = 0f;
                NotifyPropertyChanged(nameof(CalibrationLiveText));
                NotifyPropertyChanged(nameof(CalibrationFeedback));
                NotifyPropertyChanged(nameof(LipSyncStatus));
                NotifyPropertyChanged(nameof(AudioLinkLiveMeter));
            }
        }

        private void HandleAvatarChanged()
        {
            RebuildAvatarChoices();
            RefreshAllBindings();
            UpdateTailAndWingSectionVisibility();
        }

        private void UpdateTailAndWingSectionVisibility()
        {
            var cfg = PluginConfig.Instance;
            bool showTail = cfg == null || cfg.AvatarHasTail;
            bool showWings = cfg != null && cfg.AvatarHasWings;

            Transform scrollContent = _wingHeaderRow != null
                ? _wingHeaderRow.transform.parent
                : (_tailHeaderRow != null ? _tailHeaderRow.transform.parent : null);

            SetSettingRowActive(_tailFloorRow, scrollContent, showTail);
            SetSettingRowActive(_tailHeaderRow, scrollContent, showTail);
            SetSettingRowActive(_tailPitchRow, scrollContent, showTail);
            SetSettingRowActive(_tailYawRow, scrollContent, showTail);
            SetSettingRowActive(_tailWagRow, scrollContent, showTail);
            SetSettingRowActive(_tailWagSpeedRow, scrollContent, showTail);
            SetSettingRowActive(_tailWagAmpRow, scrollContent, showTail);
            SetSettingRowActive(_tailWagVertRow, scrollContent, showTail);

            SetSettingRowActive(_wingHeaderRow, scrollContent, showWings);
            SetSettingRowActive(_wingFoldRow, scrollContent, showWings);
            SetSettingRowActive(_wingPitchRow, scrollContent, showWings);
            SetSettingRowActive(_wingFlapRow, scrollContent, showWings);
            SetSettingRowActive(_wingFlapSpeedRow, scrollContent, showWings);
            SetSettingRowActive(_wingFlapAmpRow, scrollContent, showWings);

            if (scrollContent is RectTransform rt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            }
        }

        private static void SetSettingRowActive(GameObject rowObj, Transform scrollContent, bool active)
        {
            if (rowObj == null) return;
            Transform tr = rowObj.transform;
            if (scrollContent != null)
            {
                while (tr.parent != null && tr.parent != scrollContent)
                {
                    tr = tr.parent;
                }
            }
            if (tr.gameObject.activeSelf != active)
                tr.gameObject.SetActive(active);
        }

        private void RebuildAvatarChoices()
        {
            var list = new List<object> { NoneChoice };
            if (_manager != null)
            {
                _manager.RefreshAvatarList();
                foreach (var a in _manager.AvailableAvatars)
                    list.Add(a.DisplayName);
            }
            AvatarChoices = list;
            NotifyPropertyChanged(nameof(AvatarChoices));
            if (_avatarDropdown != null)
            {
                _avatarDropdown.Values = AvatarChoices;
                _avatarDropdown.UpdateChoices();
                _avatarDropdown.Value = SelectedAvatar;
            }
        }

        private void RebuildMicrophones()
        {
            var list = new List<object> { DefaultMicChoice };
            try
            {
                foreach (var dev in Microphone.devices)
                {
                    if (!string.IsNullOrWhiteSpace(dev))
                        list.Add(dev);
                }
            }
            catch { /* ignore */ }
            MicrophoneChoices = list;
            NotifyPropertyChanged(nameof(MicrophoneChoices));
            if (_micDropdown != null)
            {
                _micDropdown.Values = MicrophoneChoices;
                _micDropdown.UpdateChoices();
                _micDropdown.Value = SelectedMicrophone;
            }
        }

        private void RefreshAllBindings()
        {
            NotifyPropertyChanged(nameof(Enabled));
            NotifyPropertyChanged(nameof(VisibleInVR));
            NotifyPropertyChanged(nameof(SelectedAvatar));
            NotifyPropertyChanged(nameof(AvatarHasTail));
            NotifyPropertyChanged(nameof(AvatarHasWings));
            NotifyPropertyChanged(nameof(HeaderStatus));
            NotifyPropertyChanged(nameof(AvatarDetailsLine1));
            NotifyPropertyChanged(nameof(AvatarDetailsLine2));
            NotifyPropertyChanged(nameof(CalibrationMode));
            NotifyPropertyChanged(nameof(ManualScale));
            NotifyPropertyChanged(nameof(ArmScaleMultiplier));
            NotifyPropertyChanged(nameof(FloorOffset));
            NotifyPropertyChanged(nameof(HeadZOffset));
            NotifyPropertyChanged(nameof(HandForwardOffset));
            NotifyPropertyChanged(nameof(HandUpOffset));
            NotifyPropertyChanged(nameof(HandSideOffset));
            NotifyPropertyChanged(nameof(HandRollOffset));
            NotifyPropertyChanged(nameof(HandPitchOffset));
            NotifyPropertyChanged(nameof(AlignPalmToSaber));
            NotifyPropertyChanged(nameof(CloseHandsOnSabers));
            NotifyPropertyChanged(nameof(FingerGripStrength));
            NotifyPropertyChanged(nameof(EnableDynamicArmStretch));
            NotifyPropertyChanged(nameof(EnableWalkAnimation));
            NotifyPropertyChanged(nameof(EnableTailFloorCollider));
            NotifyPropertyChanged(nameof(TailPitchOffset));
            NotifyPropertyChanged(nameof(TailYawOffset));
            NotifyPropertyChanged(nameof(EnableTailWag));
            NotifyPropertyChanged(nameof(TailWagSpeed));
            NotifyPropertyChanged(nameof(TailWagAmplitude));
            NotifyPropertyChanged(nameof(TailWagVertical));
            NotifyPropertyChanged(nameof(WingFoldOffset));
            NotifyPropertyChanged(nameof(WingPitchOffset));
            NotifyPropertyChanged(nameof(EnableWingFlap));
            NotifyPropertyChanged(nameof(WingFlapSpeed));
            NotifyPropertyChanged(nameof(WingFlapAmplitude));
            NotifyPropertyChanged(nameof(AvatarQuality));
            NotifyPropertyChanged(nameof(EnableAudioLink));
            NotifyPropertyChanged(nameof(AudioLinkIntensity));
            NotifyPropertyChanged(nameof(AudioLinkTestButtonText));
            NotifyPropertyChanged(nameof(AudioLinkLiveMeter));
            NotifyPropertyChanged(nameof(CalibrationLiveText));
            NotifyPropertyChanged(nameof(CalibrationFeedback));
            NotifyPropertyChanged(nameof(ShowMenuMirrorPreview));
            NotifyPropertyChanged(nameof(LipSyncStatus));
        }

        // --- Actions ---
        [UIAction("ReloadAvatars")]
        public void ReloadAvatars()
        {
            _manager?.ReloadCurrentAvatar();
            RebuildAvatarChoices();
            RefreshAllBindings();
        }

        [UIAction("ToggleMirror")]
        public void ToggleMirror()
        {
            PluginConfig.Instance.ShowMenuMirrorPreview = !PluginConfig.Instance.ShowMenuMirrorPreview;
            PluginConfig.Instance.Changed();
            _manager?.SyncMirrorPreference();
            NotifyPropertyChanged(nameof(ShowMenuMirrorPreview));
        }

        [UIAction("CalibrateTPose")]
        public void CalibrateTPose()
        {
            var ik = _manager?.CurrentAvatar?.IKController;
            if (ik != null)
                ik.StartTimedUnifiedTPoseCalibration(4f);
            else
                _calibrationFeedback = ModLocalization.T("no_avatar");
            RefreshAllBindings();
        }

        [UIAction("ResetCalibration")]
        public void ResetCalibration()
        {
            var ik = _manager?.CurrentAvatar?.IKController;
            ik?.ResetCalibration();
            _calibrationFeedback = ModLocalization.T("cal_reset");
            RefreshAllBindings();
        }

        [UIAction("ResetTail")]
        public void ResetTail()
        {
            var cfg = PluginConfig.Instance;
            cfg.TailPitchOffset = 0f;
            cfg.TailYawOffset = 0f;
            cfg.EnableTailFloorCollider = true;
            cfg.EnableTailWag = true;
            cfg.TailWagSpeed = 1.2f;
            cfg.TailWagAmplitude = 16f;
            cfg.TailWagVertical = 4f;
            cfg.Changed();
            RefreshAllBindings();
        }

        [UIAction("ResetWings")]
        public void ResetWings()
        {
            var cfg = PluginConfig.Instance;
            cfg.WingFoldOffset = 0f;
            cfg.WingPitchOffset = 0f;
            cfg.EnableWingFlap = true;
            cfg.WingFlapSpeed = 0.45f;
            cfg.WingFlapAmplitude = 14f;
            cfg.Changed();
            RefreshAllBindings();
        }

        [UIAction("ToggleAudioLinkTest")]
        public void ToggleAudioLinkTest()
        {
            var al = _manager?.CurrentAvatar?.AudioLink;
            if (al != null)
            {
                al.DemoTestActive = !al.DemoTestActive;
            }
            NotifyPropertyChanged(nameof(AudioLinkTestButtonText));
            NotifyPropertyChanged(nameof(AudioLinkLiveMeter));
        }

        [UIAction("RefreshMics")]
        public void RefreshMics()
        {
            RebuildMicrophones();
            _manager?.RefreshMicrophone();
            NotifyPropertyChanged(nameof(SelectedMicrophone));
            NotifyPropertyChanged(nameof(LipSyncStatus));
        }

        // --- Live Readouts ---
        [UIValue("HeaderStatus")]
        public string HeaderStatus
        {
            get
            {
                var cur = _manager?.CurrentAvatar;
                if (!PluginConfig.Instance.Enabled) return "Désactivé";
                return cur != null ? $"Actif : {cur.Manifest.avatarName}" : "Aucun avatar";
            }
        }

        [UIValue("AvatarDetailsLine1")]
        public string AvatarDetailsLine1
        {
            get
            {
                var cur = _manager?.CurrentAvatar;
                if (cur == null) return ModLocalization.T("no_avatar_hint");
                return $"Avatar: {cur.Manifest.avatarName}  |  PhysBones: {cur.PhysBones?.ActiveChainCount ?? 0} ({cur.PhysBones?.ActiveBoneCount ?? 0} bones)";
            }
        }

        [UIValue("AvatarDetailsLine2")]
        public string AvatarDetailsLine2
        {
            get
            {
                var cur = _manager?.CurrentAvatar;
                if (cur == null) return "";
                string lip = cur.LipSync != null && cur.LipSync.HasVisemes ? "Visemes OK" : "Jaw";
                string rig = cur.Manifest.isDigitigrade ? "Digitigrade" : "Standard";
                return $"Rig: {rig}  |  LipSync: {lip}  |  Eye: {cur.Manifest.eyeHeight:F2}m  |  Span: {cur.Manifest.armSpan:F2}m";
            }
        }

        [UIValue("CalibrationLiveText")]
        public string CalibrationLiveText
        {
            get
            {
                var ik = _manager?.CurrentAvatar?.IKController;
                if (ik == null) return ModLocalization.T("no_avatar");
                return ModLocalization.Fmt("cal_live_fmt",
                    ik.LiveHeadHeight,
                    ik.IsFpfcOrIdleHands ? 0f : ik.LiveHandDistance,
                    ik.AppliedScale,
                    PluginConfig.Instance.ArmScaleMultiplier);
            }
        }

        [UIValue("CalibrationFeedback")]
        public string CalibrationFeedback
        {
            get
            {
                var ik = _manager?.CurrentAvatar?.IKController;
                if (ik != null && !string.IsNullOrEmpty(ik.CalibrationStatusMessage))
                    return ik.CalibrationStatusMessage;
                return ModLocalization.T("cal_default_hint");
            }
        }

        [UIValue("AudioLinkTestButtonText")]
        public string AudioLinkTestButtonText
        {
            get
            {
                var al = _manager?.CurrentAvatar?.AudioLink;
                return (al != null && al.DemoTestActive)
                    ? ModLocalization.T("audiolink_test_stop")
                    : ModLocalization.T("audiolink_test_start");
            }
        }

        [UIValue("AudioLinkLiveMeter")]
        public string AudioLinkLiveMeter
        {
            get
            {
                var al = _manager?.CurrentAvatar?.AudioLink;
                if (al == null) return ModLocalization.T("no_avatar");
                int b = Mathf.RoundToInt(Mathf.Clamp01(al.Bass) * 5f);
                int m = Mathf.RoundToInt(Mathf.Clamp01(al.HighMid) * 5f);
                int t = Mathf.RoundToInt(Mathf.Clamp01(al.Treble) * 5f);
                string mode = al.DemoTestActive ? "DEMO" : $"{al.ReactiveMaterialCount}m";
                return $"{mode} B[{new string('|', b)}{new string('.', 5 - b)}] M[{new string('|', m)}{new string('.', 5 - m)}] A[{new string('|', t)}{new string('.', 5 - t)}]";
            }
        }

        [UIValue("LipSyncStatus")]
        public string LipSyncStatus
        {
            get
            {
                var ls = _manager?.CurrentAvatar?.LipSync;
                if (ls == null) return ModLocalization.T("no_avatar");
                if (!PluginConfig.Instance.EnableLipSync) return "LipSync OFF";
                int bars = Mathf.RoundToInt(Mathf.Clamp01(ls.CurrentVoiceLevel) * 10f);
                return $"Mic: {ls.ActiveMicrophoneName}  [{new string('|', bars)}{new string('.', 10 - bars)}]";
            }
        }

        // --- Bindable Settings ---
        [UIValue("Enabled")]
        public bool Enabled
        {
            get => PluginConfig.Instance.Enabled;
            set { _manager?.SetEnabled(value); NotifyPropertyChanged(nameof(HeaderStatus)); }
        }

        [UIValue("AutoToggleCustomAvatars")]
        public bool AutoToggleCustomAvatars
        {
            get => PluginConfig.Instance.AutoToggleCustomAvatars;
            set { PluginConfig.Instance.AutoToggleCustomAvatars = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("SelectedAvatar")]
        public string SelectedAvatar
        {
            get => _manager?.CurrentAvatar?.Entry?.DisplayName ?? NoneChoice;
            set
            {
                if (_manager == null) return;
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

        [UIValue("AvatarHasTail")]
        public bool AvatarHasTail
        {
            get => PluginConfig.Instance.AvatarHasTail;
            set
            {
                PluginConfig.Instance.AvatarHasTail = value;
                if (_manager?.CurrentAvatar?.Entry != null)
                    PluginConfig.Instance.FeaturesConfiguredAvatar = _manager.CurrentAvatar.Entry.FileName;
                PluginConfig.Instance.Changed();
                NotifyPropertyChanged(nameof(AvatarHasTail));
                UpdateTailAndWingSectionVisibility();
            }
        }

        [UIValue("AvatarHasWings")]
        public bool AvatarHasWings
        {
            get => PluginConfig.Instance.AvatarHasWings;
            set
            {
                PluginConfig.Instance.AvatarHasWings = value;
                if (_manager?.CurrentAvatar?.Entry != null)
                    PluginConfig.Instance.FeaturesConfiguredAvatar = _manager.CurrentAvatar.Entry.FileName;
                PluginConfig.Instance.Changed();
                NotifyPropertyChanged(nameof(AvatarHasWings));
                UpdateTailAndWingSectionVisibility();
            }
        }

        [UIValue("CalibrationMode")]
        public string CalibrationMode
        {
            get
            {
                string m = PluginConfig.Instance.CalibrationMode ?? "Auto";
                return (m.Equals("Manual", StringComparison.OrdinalIgnoreCase) || m.Equals("Manuel", StringComparison.OrdinalIgnoreCase))
                    ? "Manuel"
                    : "Auto";
            }
            set { PluginConfig.Instance.CalibrationMode = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("ManualScale")]
        public float ManualScale
        {
            get => PluginConfig.Instance.ManualScale;
            set { PluginConfig.Instance.ManualScale = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("ArmScaleMultiplier")]
        public float ArmScaleMultiplier
        {
            get => PluginConfig.Instance.ArmScaleMultiplier;
            set { PluginConfig.Instance.ArmScaleMultiplier = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("FloorOffset")]
        public float FloorOffset
        {
            get => PluginConfig.Instance.FloorOffset;
            set { PluginConfig.Instance.FloorOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HeadZOffset")]
        public float HeadZOffset
        {
            get => PluginConfig.Instance.HeadZOffset;
            set { PluginConfig.Instance.HeadZOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HandForwardOffset")]
        public float HandForwardOffset
        {
            get => PluginConfig.Instance.HandForwardOffset;
            set { PluginConfig.Instance.HandForwardOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HandUpOffset")]
        public float HandUpOffset
        {
            get => PluginConfig.Instance.HandUpOffset;
            set { PluginConfig.Instance.HandUpOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HandSideOffset")]
        public float HandSideOffset
        {
            get => PluginConfig.Instance.HandSideOffset;
            set { PluginConfig.Instance.HandSideOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HandRollOffset")]
        public float HandRollOffset
        {
            get => PluginConfig.Instance.HandRollOffset;
            set { PluginConfig.Instance.HandRollOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HandPitchOffset")]
        public float HandPitchOffset
        {
            get => PluginConfig.Instance.HandPitchOffset;
            set { PluginConfig.Instance.HandPitchOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("AlignPalmToSaber")]
        public bool AlignPalmToSaber
        {
            get => PluginConfig.Instance.AlignPalmToSaber;
            set { PluginConfig.Instance.AlignPalmToSaber = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("CloseHandsOnSabers")]
        public bool CloseHandsOnSabers
        {
            get => PluginConfig.Instance.CloseHandsOnSabers;
            set { PluginConfig.Instance.CloseHandsOnSabers = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("FingerGripStrength")]
        public float FingerGripStrength
        {
            get => PluginConfig.Instance.FingerGripStrength;
            set { PluginConfig.Instance.FingerGripStrength = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableDynamicArmStretch")]
        public bool EnableDynamicArmStretch
        {
            get => PluginConfig.Instance.EnableDynamicArmStretch;
            set { PluginConfig.Instance.EnableDynamicArmStretch = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableWalkAnimation")]
        public bool EnableWalkAnimation
        {
            get => PluginConfig.Instance.EnableWalkAnimation;
            set { PluginConfig.Instance.EnableWalkAnimation = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableLipSync")]
        public bool EnableLipSync
        {
            get => PluginConfig.Instance.EnableLipSync;
            set
            {
                PluginConfig.Instance.EnableLipSync = value;
                PluginConfig.Instance.Changed();
                _manager?.RefreshMicrophone();
            }
        }

        [UIValue("SelectedMicrophone")]
        public string SelectedMicrophone
        {
            get => string.IsNullOrEmpty(PluginConfig.Instance.MicrophoneDevice) ? DefaultMicChoice : PluginConfig.Instance.MicrophoneDevice;
            set
            {
                PluginConfig.Instance.MicrophoneDevice = (value == DefaultMicChoice) ? "" : value;
                PluginConfig.Instance.Changed();
                _manager?.RefreshMicrophone();
            }
        }

        [UIValue("LipSyncSensitivity")]
        public float LipSyncSensitivity
        {
            get => PluginConfig.Instance.LipSyncSensitivity;
            set { PluginConfig.Instance.LipSyncSensitivity = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("LipSyncThreshold")]
        public float LipSyncThreshold
        {
            get => PluginConfig.Instance.LipSyncThreshold;
            set { PluginConfig.Instance.LipSyncThreshold = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableEyeBlink")]
        public bool EnableEyeBlink
        {
            get => PluginConfig.Instance.EnableEyeBlink;
            set { PluginConfig.Instance.EnableEyeBlink = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnablePhysBones")]
        public bool EnablePhysBones
        {
            get => PluginConfig.Instance.EnablePhysBones;
            set { PluginConfig.Instance.EnablePhysBones = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("PhysBoneIntensity")]
        public float PhysBoneIntensity
        {
            get => PluginConfig.Instance.PhysBoneIntensity;
            set { PluginConfig.Instance.PhysBoneIntensity = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("PhysBoneGravityScale")]
        public float PhysBoneGravityScale
        {
            get => PluginConfig.Instance.PhysBoneGravityScale;
            set { PluginConfig.Instance.PhysBoneGravityScale = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableColliders")]
        public bool EnableColliders
        {
            get => PluginConfig.Instance.EnableColliders;
            set { PluginConfig.Instance.EnableColliders = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableTailFloorCollider")]
        public bool EnableTailFloorCollider
        {
            get => PluginConfig.Instance.EnableTailFloorCollider;
            set { PluginConfig.Instance.EnableTailFloorCollider = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("TailPitchOffset")]
        public float TailPitchOffset
        {
            get => PluginConfig.Instance.TailPitchOffset;
            set { PluginConfig.Instance.TailPitchOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("TailYawOffset")]
        public float TailYawOffset
        {
            get => PluginConfig.Instance.TailYawOffset;
            set { PluginConfig.Instance.TailYawOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableTailWag")]
        public bool EnableTailWag
        {
            get => PluginConfig.Instance.EnableTailWag;
            set { PluginConfig.Instance.EnableTailWag = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("TailWagSpeed")]
        public float TailWagSpeed
        {
            get => PluginConfig.Instance.TailWagSpeed;
            set { PluginConfig.Instance.TailWagSpeed = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("TailWagAmplitude")]
        public float TailWagAmplitude
        {
            get => PluginConfig.Instance.TailWagAmplitude;
            set { PluginConfig.Instance.TailWagAmplitude = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("TailWagVertical")]
        public float TailWagVertical
        {
            get => PluginConfig.Instance.TailWagVertical;
            set { PluginConfig.Instance.TailWagVertical = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("WingFoldOffset")]
        public float WingFoldOffset
        {
            get => PluginConfig.Instance.WingFoldOffset;
            set { PluginConfig.Instance.WingFoldOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("WingPitchOffset")]
        public float WingPitchOffset
        {
            get => PluginConfig.Instance.WingPitchOffset;
            set { PluginConfig.Instance.WingPitchOffset = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("EnableWingFlap")]
        public bool EnableWingFlap
        {
            get => PluginConfig.Instance.EnableWingFlap;
            set { PluginConfig.Instance.EnableWingFlap = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("WingFlapSpeed")]
        public float WingFlapSpeed
        {
            get => PluginConfig.Instance.WingFlapSpeed;
            set { PluginConfig.Instance.WingFlapSpeed = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("WingFlapAmplitude")]
        public float WingFlapAmplitude
        {
            get => PluginConfig.Instance.WingFlapAmplitude;
            set { PluginConfig.Instance.WingFlapAmplitude = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("AvatarQuality")]
        public string AvatarQuality
        {
            get
            {
                string q = PluginConfig.Instance.AvatarQuality ?? "Haute";
                return QualityPresets.Contains(q) ? q : "Haute";
            }
            set
            {
                PluginConfig.Instance.AvatarQuality = value;
                PluginConfig.Instance.Changed();
                _manager?.NotifyQualityConfigChanged();
                NotifyPropertyChanged(nameof(AvatarQuality));
            }
        }

        [UIValue("EnableAudioLink")]
        public bool EnableAudioLink
        {
            get => PluginConfig.Instance.EnableAudioLink;
            set { PluginConfig.Instance.EnableAudioLink = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("AudioLinkIntensity")]
        public float AudioLinkIntensity
        {
            get => PluginConfig.Instance.AudioLinkIntensity;
            set
            {
                PluginConfig.Instance.AudioLinkIntensity = value;
                PluginConfig.Instance.Changed();
                NotifyPropertyChanged(nameof(AudioLinkIntensity));
            }
        }

        [UIValue("VisibleInVR")]
        public bool VisibleInVR
        {
            get => PluginConfig.Instance.VisibleInVR;
            set
            {
                PluginConfig.Instance.VisibleInVR = value;
                PluginConfig.Instance.Changed();
                NotifyPropertyChanged(nameof(VisibleInVR));
            }
        }

        [UIValue("VisibleInFirstPerson")]
        public bool VisibleInFirstPerson
        {
            get => PluginConfig.Instance.VisibleInFirstPerson;
            set { PluginConfig.Instance.VisibleInFirstPerson = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("HideHeadInFirstPerson")]
        public bool HideHeadInFirstPerson
        {
            get => PluginConfig.Instance.HideHeadInFirstPerson;
            set { PluginConfig.Instance.HideHeadInFirstPerson = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("ShowInMenu")]
        public bool ShowInMenu
        {
            get => PluginConfig.Instance.ShowInMenu;
            set { PluginConfig.Instance.ShowInMenu = value; PluginConfig.Instance.Changed(); }
        }

        [UIValue("ShowMenuMirrorPreview")]
        public bool ShowMenuMirrorPreview
        {
            get => PluginConfig.Instance.ShowMenuMirrorPreview;
            set
            {
                PluginConfig.Instance.ShowMenuMirrorPreview = value;
                PluginConfig.Instance.Changed();
                _manager?.SyncMirrorPreference();
            }
        }

        [UIValue("AvatarBrightness")]
        public float AvatarBrightness
        {
            get => PluginConfig.Instance.AvatarBrightness;
            set
            {
                PluginConfig.Instance.AvatarBrightness = value;
                PluginConfig.Instance.Changed();
                _manager?.NotifyVisualConfigChanged();
            }
        }

        [UIValue("AvatarBloom")]
        public float AvatarBloom
        {
            get => PluginConfig.Instance.AvatarBloom;
            set
            {
                PluginConfig.Instance.AvatarBloom = value;
                PluginConfig.Instance.Changed();
                _manager?.NotifyVisualConfigChanged();
            }
        }
    }
}
