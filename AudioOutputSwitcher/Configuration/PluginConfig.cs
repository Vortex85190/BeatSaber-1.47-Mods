using System.Runtime.CompilerServices;
using IPA.Config.Stores;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace AudioOutputSwitcher.Configuration
{
    public class PluginConfig
    {
        public const string WindowsDefaultOption = "Par défaut Windows";

        public static PluginConfig Instance { get; set; } = new();

        public virtual bool Enabled { get; set; } = true;

        public virtual string FpfcDeviceName { get; set; } = WindowsDefaultOption;

        public virtual string VrDeviceName { get; set; } = WindowsDefaultOption;

        public virtual bool ResetUnityAudioOnSwitch { get; set; } = true;

        public virtual bool DisableOpenXrInFpfc { get; set; } = true;

        public virtual void Changed()
        {
        }
    }
}
