using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using IPA.Config.Stores;
using IPA.Config.Stores.Attributes;
using IPA.Config.Stores.Converters;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]
namespace BeatVoiceChat.Configuration
{
    public class PlayerVoiceSettings
    {
        public virtual float Volume { get; set; } = 1.0f;
        public virtual bool Muted { get; set; } = false;
    }

    internal class PluginConfig
    {
        public static PluginConfig Instance { get; set; } = null!;

        public const string DefaultMicOption = "Par défaut (Système)";

        public virtual bool Enabled { get; set; } = true;
        public virtual string MicrophoneDevice { get; set; } = DefaultMicOption;
        public virtual bool SelfMuted { get; set; } = false;
        public virtual bool PushToTalk { get; set; } = false;
        public virtual float VadThreshold { get; set; } = 0.015f;
        public virtual float MicGain { get; set; } = 1.0f;
        public virtual float MasterVolume { get; set; } = 1.0f;
        public virtual bool MuteAllRemote { get; set; } = false;

        [UseConverter(typeof(DictionaryConverter<PlayerVoiceSettings>))]
        public virtual Dictionary<string, PlayerVoiceSettings> PlayerSettings { get; set; } = new();

        public PlayerVoiceSettings GetOrCreatePlayerSettings(string userId)
        {
            if (string.IsNullOrEmpty(userId))
                return new PlayerVoiceSettings();

            if (!PlayerSettings.TryGetValue(userId, out var settings) || settings == null)
            {
                settings = new PlayerVoiceSettings();
                PlayerSettings[userId] = settings;
            }
            return settings;
        }

        public virtual void Changed()
        {
        }
    }
}
