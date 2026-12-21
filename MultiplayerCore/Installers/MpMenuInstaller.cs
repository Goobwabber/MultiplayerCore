using BGNet.Core.GameLift;
using MultiplayerCore.Objects;
using MultiplayerCore.Patchers;
using MultiplayerCore.UI;
using Zenject;

namespace MultiplayerCore.Installers
{
    internal class MpMenuInstaller : MonoInstaller
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<MpColorsUI>().AsSingle();
            Container.BindInterfacesAndSelfTo<MpRequirementsUI>().AsSingle();
            Container.BindInterfacesAndSelfTo<MpPerPlayerUI>().AsSingle();
            Container.BindInterfacesAndSelfTo<MpLoadingIndicator>().AsSingle();
            Container.BindInterfacesTo<EntitlementContext>().AsSingle();
            Container.BindInterfacesAndSelfTo<GameServerPlayerTableCellPatcher>().AsSingle();
            Container.BindInterfacesAndSelfTo<BeatmapSelectionViewPatcher>().AsSingle();
            Container.BindInterfacesAndSelfTo<LateJoinCancellationPatcher>().AsSingle();

			if (Container.HasBinding<IGameLiftPlayerSessionProvider>())
			{
				Plugin.Logger.Trace("IGameLiftPlayerSessionProvider found in MenuInstaller");
			}

			//Container.Rebind<IGameLiftPlayerSessionProvider>()
	  //          .To<CustomPlayerSessionProvider>()
	  //          .AsSingle();

			// Inject sira stuff that didn't get injected on appinit
			Container.Inject(Container.Resolve<NetworkPlayerEntitlementChecker>());
        }

	}
}
