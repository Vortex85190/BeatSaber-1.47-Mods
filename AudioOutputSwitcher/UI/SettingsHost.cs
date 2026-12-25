using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using AudioOutputSwitcher.Audio;
using AudioOutputSwitcher.Configuration;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Settings;
using Zenject;

namespace AudioOutputSwitcher.UI
{
    internal sealed class SettingsHost : INotifyPropertyChanged, IInitializable, IDisposable
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private readonly BSMLSettings _bsmlSettings;
        private List<object> _deviceOptions = new() { PluginConfig.WindowsDefaultOption };
        private string _statusText = string.Empty;
        private bool _registered;

        public SettingsHost(BSMLSettings bsmlSettings)
        {
            _bsmlSettings = bsmlSettings;
            RefreshDeviceList(notify: false);
            _statusText = Plugin.LastStatusMessage;
        }

        public void Initialize()
        {
            try
            {
                _bsmlSettings.AddSettingsMenu(
                    "Audio Output Switcher",
                    "AudioOutputSwitcher.UI.Settings.bsml",
                    this);
                _registered = true;
                Plugin.Log.Info("Registered BSML settings menu: Audio Output Switcher");
            }
            catch (Exception ex)
            {
                Plugin.Log.Error($"Failed to register BSML settings menu: {ex}");
            }

            if (PluginConfig.Instance.Enabled)
            {
                Plugin.ApplyForCurrentMode(allowUnityReset: PluginConfig.Instance.ResetUnityAudioOnSwitch, isStartup: true);
                StatusText = Plugin.LastStatusMessage;
            }
        }

        public void Dispose()
        {
            if (!_registered)
                return;

            try
            {
                _bsmlSettings.RemoveSettingsMenu(this);
            }
            catch
            {
            }
            finally
            {
                _registered = false;
            }
        }

        [UIValue("mode-label")]
        public string ModeLabel => Plugin.IsFpfcMode
            ? "Mode de démarrage détecté : FPFC (Desktop)"
            : "Mode de démarrage détecté : VR";

        [UIValue("enabled")]
        public bool Enabled
        {
            get => PluginConfig.Instance.Enabled;
            set
            {
                PluginConfig.Instance.Enabled = value;
                PluginConfig.Instance.Changed();
                Notify();
                if (value)
                {
                    ApplyNow();
                }
            }
        }

        [UIValue("fpfc-device")]
        public string FpfcDevice
        {
            get => EnsureOptionExists(PluginConfig.Instance.FpfcDeviceName);
            set
            {
                PluginConfig.Instance.FpfcDeviceName = value;
                PluginConfig.Instance.Changed();
                Notify();
                if (Plugin.IsFpfcMode && PluginConfig.Instance.Enabled)
                {
                    ApplyNow();
                }
            }
        }

        [UIValue("vr-device")]
        public string VrDevice
        {
            get => EnsureOptionExists(PluginConfig.Instance.VrDeviceName);
            set
            {
                PluginConfig.Instance.VrDeviceName = value;
                PluginConfig.Instance.Changed();
                Notify();
                if (!Plugin.IsFpfcMode && PluginConfig.Instance.Enabled)
                {
                    ApplyNow();
                }
            }
        }

        [UIValue("reset-audio")]
        public bool ResetUnityAudio
        {
            get => PluginConfig.Instance.ResetUnityAudioOnSwitch;
            set
            {
                PluginConfig.Instance.ResetUnityAudioOnSwitch = value;
                PluginConfig.Instance.Changed();
                Notify();
            }
        }

        [UIValue("disable-xr-fpfc")]
        public bool DisableOpenXrInFpfc
        {
            get => PluginConfig.Instance.DisableOpenXrInFpfc;
            set
            {
                PluginConfig.Instance.DisableOpenXrInFpfc = value;
                PluginConfig.Instance.Changed();
                Notify();
                if (value && Plugin.IsFpfcMode && PluginConfig.Instance.Enabled)
                {
                    ApplyNow();
                }
            }
        }

        [UIValue("device-options")]
        public List<object> DeviceOptions => _deviceOptions;

        [UIValue("status-text")]
        public string StatusText
        {
            get => _statusText;
            private set
            {
                _statusText = value;
                Notify();
            }
        }

        [UIAction("apply-now")]
        public void ApplyNow()
        {
            Plugin.ApplyForCurrentMode(allowUnityReset: PluginConfig.Instance.ResetUnityAudioOnSwitch);
            StatusText = Plugin.LastStatusMessage;
        }

        [UIAction("refresh-devices")]
        public void RefreshDevices()
        {
            RefreshDeviceList(notify: true);
            StatusText = $"{_deviceOptions.Count - 1} périphérique(s) audio actif(s) détecté(s).";
        }

        private void RefreshDeviceList(bool notify)
        {
            var list = new List<object> { PluginConfig.WindowsDefaultOption };
            try
            {
                var devices = WindowsAudioRouter.GetActivePlaybackDevices();
                foreach (var d in devices)
                {
                    if (!list.Contains(d.FriendlyName))
                        list.Add(d.FriendlyName);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Error($"RefreshDeviceList error: {ex}");
            }

            if (!string.IsNullOrWhiteSpace(PluginConfig.Instance.FpfcDeviceName) && !list.Contains(PluginConfig.Instance.FpfcDeviceName))
                list.Add(PluginConfig.Instance.FpfcDeviceName);
            if (!string.IsNullOrWhiteSpace(PluginConfig.Instance.VrDeviceName) && !list.Contains(PluginConfig.Instance.VrDeviceName))
                list.Add(PluginConfig.Instance.VrDeviceName);

            _deviceOptions = list;
            if (notify)
            {
                Notify(nameof(DeviceOptions));
                Notify(nameof(FpfcDevice));
                Notify(nameof(VrDevice));
            }
        }

        private string EnsureOptionExists(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return PluginConfig.WindowsDefaultOption;
            if (!_deviceOptions.Contains(name))
                _deviceOptions.Add(name);
            return name;
        }

        private void Notify([CallerMemberName] string? prop = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
        }
    }
}
