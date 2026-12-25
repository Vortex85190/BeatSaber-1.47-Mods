using BeatVoiceChat.Audio;
using BeatVoiceChat.Configuration;
using BeatVoiceChat.UI;
using IPA;
using IPA.Config;
using IPA.Config.Stores;
using SiraUtil.Zenject;
using IPALogger = IPA.Logging.Logger;

namespace BeatVoiceChat
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public class Plugin
    {
        internal static IPALogger Log { get; private set; } = null!;

        [Init]
        public Plugin(IPALogger logger, Config conf, Zenjector zenjector)
        {
            Log = logger;
            PluginConfig.Instance = conf.Generated<PluginConfig>();

            zenjector.UseLogger(logger);

            zenjector.Install(Location.App, container =>
            {
                container.BindInterfacesAndSelfTo<VoiceManager>().AsSingle();
            });

            zenjector.Install(Location.Menu, container =>
            {
                container.BindInterfacesTo<VoiceSettingsHost>().AsSingle();
            });

            Log.Info("BeatVoiceChat initialized.");
        }
    }
}
