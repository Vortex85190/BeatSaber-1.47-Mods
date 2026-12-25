using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.GameplaySetup;
using BeatSaberMarkupLanguage.Settings;
using BeatVoiceChat.Audio;
using BeatVoiceChat.Configuration;
using Zenject;

namespace BeatVoiceChat.UI
{
    internal sealed class VoiceSettingsHost : INotifyPropertyChanged, IInitializable, IDisposable
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private const string NoPlayersOption = "(Aucun autre joueur connecté)";

        private readonly BSMLSettings _bsmlSettings;
        private readonly GameplaySetup _gameplaySetup;
        private readonly VoiceManager _voiceManager;

        private List<object> _micOptions = new() { PluginConfig.DefaultMicOption };
        private List<object> _playerOptions = new() { NoPlayersOption };
        private readonly Dictionary<string, string> _displayToUserId = new();
        private string _selectedPlayerDisplay = NoPlayersOption;
        private bool _registeredSettings;
        private bool _registeredTab;

        public VoiceSettingsHost(
            BSMLSettings bsmlSettings,
            GameplaySetup gameplaySetup,
            VoiceManager voiceManager)
        {
            _bsmlSettings = bsmlSettings;
            _gameplaySetup = gameplaySetup;
            _voiceManager = voiceManager;
            RefreshMicrophones(notify: false);
            RefreshPlayers(notify: false);
        }

        public void Initialize()
        {
            try
            {
                _bsmlSettings.AddSettingsMenu(
                    "Beat Voice Chat",
                    "BeatVoiceChat.UI.VoiceSettings.bsml",
                    this);
                _registeredSettings = true;
            }
            catch (Exception ex)
            {
                Plugin.Log.Error($"Failed to register BSMLSettings for BeatVoiceChat: {ex}");
            }

            try
            {
                _gameplaySetup.AddTab(
                    "Voice Chat",
                    "BeatVoiceChat.UI.VoiceLobby.bsml",
                    this,
                    MenuType.Online);
                _registeredTab = true;
            }
            catch (Exception ex)
            {
                Plugin.Log.Error($"Failed to register GameplaySetup tab for BeatVoiceChat: {ex}");
            }

            _voiceManager.PlayersChanged += OnPlayersChanged;
        }

        public void Dispose()
        {
            _voiceManager.PlayersChanged -= OnPlayersChanged;

            if (_registeredSettings)
            {
                try { _bsmlSettings.RemoveSettingsMenu(this); } catch { }
                _registeredSettings = false;
            }

            if (_registeredTab)
            {
                try { _gameplaySetup.RemoveTab("Voice Chat"); } catch { }
                _registeredTab = false;
            }
        }

        private void OnPlayersChanged()
        {
            RefreshPlayers(notify: true);
        }

        // --- Global & Mic settings ---

        [UIValue("enabled")]
        public bool Enabled
        {
            get => PluginConfig.Instance.Enabled;
            set
            {
                if (PluginConfig.Instance.Enabled == value) return;
                PluginConfig.Instance.Enabled = value;
                PluginConfig.Instance.Changed();
                _voiceManager.RestartMicrophone();
                Notify();
                Notify(nameof(MicStatusText));
            }
        }

        [UIValue("self-muted")]
        public bool SelfMuted
        {
            get => PluginConfig.Instance.SelfMuted;
            set
            {
                if (PluginConfig.Instance.SelfMuted == value) return;
                PluginConfig.Instance.SelfMuted = value;
                PluginConfig.Instance.Changed();
                Notify();
                Notify(nameof(MicStatusText));
            }
        }

        [UIValue("mute-all-remote")]
        public bool MuteAllRemote
        {
            get => PluginConfig.Instance.MuteAllRemote;
            set
            {
                if (PluginConfig.Instance.MuteAllRemote == value) return;
                PluginConfig.Instance.MuteAllRemote = value;
                PluginConfig.Instance.Changed();
                _voiceManager.RefreshAllPlayerVolumes();
                Notify();
            }
        }

        [UIValue("push-to-talk")]
        public bool PushToTalk
        {
            get => PluginConfig.Instance.PushToTalk;
            set
            {
                if (PluginConfig.Instance.PushToTalk == value) return;
                PluginConfig.Instance.PushToTalk = value;
                PluginConfig.Instance.Changed();
                Notify();
                Notify(nameof(MicStatusText));
            }
        }

        [UIValue("vad-threshold")]
        public float VadThreshold
        {
            get => PluginConfig.Instance.VadThreshold;
            set
            {
                PluginConfig.Instance.VadThreshold = value;
                PluginConfig.Instance.Changed();
                Notify();
            }
        }

        [UIValue("mic-gain")]
        public float MicGain
        {
            get => PluginConfig.Instance.MicGain;
            set
            {
                PluginConfig.Instance.MicGain = value;
                PluginConfig.Instance.Changed();
                Notify();
            }
        }

        [UIValue("master-volume")]
        public float MasterVolume
        {
            get => PluginConfig.Instance.MasterVolume;
            set
            {
                PluginConfig.Instance.MasterVolume = value;
                PluginConfig.Instance.Changed();
                _voiceManager.RefreshAllPlayerVolumes();
                Notify();
            }
        }

        [UIValue("mic-options")]
        public List<object> MicOptions
        {
            get => _micOptions;
            set { _micOptions = value; Notify(); }
        }

        [UIValue("mic-device")]
        public string MicDevice
        {
            get
            {
                var current = PluginConfig.Instance.MicrophoneDevice;
                return _micOptions.Contains(current) ? current : PluginConfig.DefaultMicOption;
            }
            set
            {
                PluginConfig.Instance.MicrophoneDevice = value;
                PluginConfig.Instance.Changed();
                _voiceManager.RestartMicrophone();
                Notify();
            }
        }

        [UIValue("mic-status-text")]
        public string MicStatusText
        {
            get
            {
                if (!PluginConfig.Instance.Enabled) return "Chat vocal désactivé";
                if (PluginConfig.Instance.SelfMuted) return "Micro : MUTE";
                string mode = PluginConfig.Instance.PushToTalk ? "Push-to-Talk (V / Bouton Y)" : "Détection vocale (VAD)";
                int lvl = (int)Math.Clamp(_voiceManager.CurrentMicLevel * 100f, 0f, 100f);
                return $"{mode} | Niveau micro : {lvl}%";
            }
        }

        // --- Per-player controls ---

        [UIValue("player-options")]
        public List<object> PlayerOptions
        {
            get => _playerOptions;
            set { _playerOptions = value; Notify(); }
        }

        [UIValue("selected-player")]
        public string SelectedPlayer
        {
            get => _selectedPlayerDisplay;
            set
            {
                _selectedPlayerDisplay = value;
                Notify();
                Notify(nameof(SelectedPlayerMuted));
                Notify(nameof(SelectedPlayerVolume));
            }
        }

        private string? GetSelectedUserId()
        {
            return _displayToUserId.TryGetValue(_selectedPlayerDisplay, out var uid) ? uid : null;
        }

        [UIValue("selected-player-muted")]
        public bool SelectedPlayerMuted
        {
            get
            {
                var uid = GetSelectedUserId();
                if (uid == null) return false;
                return PluginConfig.Instance.GetOrCreatePlayerSettings(uid).Muted;
            }
            set
            {
                var uid = GetSelectedUserId();
                if (uid == null) return;
                _voiceManager.SetPlayerMuted(uid, value);
                Notify();
                Notify(nameof(LobbySummaryText));
            }
        }

        [UIValue("selected-player-volume")]
        public float SelectedPlayerVolume
        {
            get
            {
                var uid = GetSelectedUserId();
                if (uid == null) return 1.0f;
                return PluginConfig.Instance.GetOrCreatePlayerSettings(uid).Volume;
            }
            set
            {
                var uid = GetSelectedUserId();
                if (uid == null) return;
                _voiceManager.SetPlayerVolume(uid, value);
                Notify();
                Notify(nameof(LobbySummaryText));
            }
        }

        [UIValue("lobby-summary-text")]
        public string LobbySummaryText
        {
            get
            {
                var players = _voiceManager.GetConnectedPlayers();
                if (players.Count == 0)
                    return "Aucun autre joueur dans la session multijoueur.";

                var parts = players.Select(p =>
                {
                    string state = p.Muted ? "MUTE" : (p.IsSpeaking ? "PARLE" : $"{(int)(p.Volume * 100)}%");
                    return $"{p.UserName} [{state}]";
                });
                return string.Join("  |  ", parts);
            }
        }

        [UIAction("refresh-mics")]
        public void RefreshMicsAction()
        {
            RefreshMicrophones(notify: true);
        }

        [UIAction("refresh-players")]
        public void RefreshPlayersAction()
        {
            RefreshPlayers(notify: true);
        }

        [UIAction("percent-formatter")]
        public string PercentFormatter(float value)
        {
            return $"{(int)Math.Round(value * 100f)}%";
        }

        private void RefreshMicrophones(bool notify)
        {
            var mics = VoiceManager.GetAvailableMicrophones();
            _micOptions = mics.Cast<object>().ToList();
            if (notify)
            {
                Notify(nameof(MicOptions));
                Notify(nameof(MicDevice));
                Notify(nameof(MicStatusText));
            }
        }

        private void RefreshPlayers(bool notify)
        {
            var players = _voiceManager.GetConnectedPlayers();
            _displayToUserId.Clear();

            if (players.Count == 0)
            {
                _playerOptions = new List<object> { NoPlayersOption };
                _selectedPlayerDisplay = NoPlayersOption;
            }
            else
            {
                var opts = new List<object>();
                foreach (var p in players)
                {
                    string label = string.IsNullOrWhiteSpace(p.UserName) ? p.UserId : p.UserName;
                    if (_displayToUserId.ContainsKey(label))
                        label = $"{label} ({p.UserId.Substring(0, Math.Min(4, p.UserId.Length))})";
                    _displayToUserId[label] = p.UserId;
                    opts.Add(label);
                }
                _playerOptions = opts;
                if (!_displayToUserId.ContainsKey(_selectedPlayerDisplay))
                    _selectedPlayerDisplay = (string)opts[0];
            }

            if (notify)
            {
                Notify(nameof(PlayerOptions));
                Notify(nameof(SelectedPlayer));
                Notify(nameof(SelectedPlayerMuted));
                Notify(nameof(SelectedPlayerVolume));
                Notify(nameof(LobbySummaryText));
                Notify(nameof(MicStatusText));
            }
        }

        private void Notify([CallerMemberName] string? propName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
