using IPA;
using IPA.Config;
using IPA.Config.Stores;
using SiraUtil.Zenject;
using VRC2BeatSaber.Avatar;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Integration;
using VRC2BeatSaber.UI;
using Logger = IPA.Logging.Logger;

namespace VRC2BeatSaber
{
    [Plugin(RuntimeOptions.DynamicInit)]
    public class Plugin
    {
        internal static Logger Log { get; private set; }

        [Init]
        public Plugin(Logger logger, Config conf, Zenjector zenjector)
        {
            Log = logger;
            PluginConfig.Instance = conf.Generated<PluginConfig>();

            zenjector.UseLogger(logger);

            // App-level persistent avatar loader, manager & CustomAvatars mutual exclusion bridge
            zenjector.Install(Location.App, container =>
            {
                container.BindInterfacesAndSelfTo<CustomAvatarsBridge>().AsSingle();
                container.Bind<AvatarLoader>().AsSingle();
                container.BindInterfacesAndSelfTo<AvatarManager>().AsSingle();
            });

            // Menu scene: Dedicated FlowCoordinator + Multi-Tab ViewController + Menu Button + Quick Tab
            zenjector.Install(Location.Menu, container =>
            {
                container.BindInterfacesAndSelfTo<MenuAvatarBinder>().AsSingle();
                container.BindInterfacesAndSelfTo<VrcAvatarUI>().AsSingle();
            });

            // Gameplay scene: PlayerTransforms tracking
            zenjector.Install(Location.Player, container =>
            {
                container.BindInterfacesAndSelfTo<PlayerAvatarBinder>().AsSingle();
            });

            Log.Info("VRC2BeatSaber 1.1.0 initialisé (Beat Saber 1.40.8 / PhysBones, LipSync Micro, Calibration Taille/Bras, Pont CustomAvatars).");
        }

        [OnEnable]
        public void OnEnable() { }

        [OnDisable]
        public void OnDisable() { }
    }
}
