using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;

namespace MultiplayerCore.Patches
{
	[HarmonyPatch]
	internal class PlatformAuthenticationTokenProviderPatch
	{
		public static readonly string DummyAuth = "77686f5f69735f72656d5f3f77686f5f69735f72656d5f3f77686f5f69735f72656d5f3f";

		[HarmonyPostfix]
		[HarmonyPatch(typeof(PlatformAuthenticationTokenProvider), nameof(PlatformAuthenticationTokenProvider.GetXPlatformAccessToken))]
		private static void GetXPlatformAccessToken(ref Task<XPlatformAccessTokenData> __result)
		{
			__result = __result.ContinueWith<XPlatformAccessTokenData>(task =>
			{
				XPlatformAccessTokenData result;
				if (task.IsFaulted || !(result = task.Result).IsValid())
				{
					Plugin.Logger.Error("An error occurred while attempting to get the auth token: " + task.Exception);
					Plugin.Logger.Warn("Failed to get auth token, returning custom authentication token!");
					return new XPlatformAccessTokenData(DummyAuth, PlatformEnvironment.Production);
				}
				Plugin.Logger.Debug("Successfully got auth token!");
				return result;
			});
		}
	}
}
