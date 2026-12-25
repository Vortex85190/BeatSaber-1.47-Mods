using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using IPA.Utilities;

namespace MultiplayerCore.Patches
{
	[HarmonyPatch]
	internal class GraphAPIClientPatch
	{
		private sealed class LoggingHttpHandler : DelegatingHandler
		{
			public LoggingHttpHandler(HttpMessageHandler innerHandler) : base(innerHandler) { }

			protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				Plugin.Logger.Debug($"SendAsync MasterServer Request called: '{request.RequestUri}'");
				try
				{
					var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
					if (!response.IsSuccessStatusCode)
					{
						Plugin.Logger.Error(
							$"An error occurred while attempting to post to the Graph API: Uri '{request.RequestUri}' StatusCode: {(int)response.StatusCode}: {response.StatusCode}");
						Plugin.Logger.Trace($"Response: {await response.Content.ReadAsStringAsync().ConfigureAwait(false)}");
					}
					return response;
				}
				catch (Exception ex)
				{
					Plugin.Logger.Error(
						$"An error occurred while attempting to post to the Graph API: Uri '{request.RequestUri}' Exception Message: " +
						$"{ex.Message + (ex.InnerException != null ? " --> " + ex.InnerException.Message : "")}");
					Plugin.Logger.Trace(ex);
					throw;
				}
			}
		}

		[HarmonyPostfix]
		[HarmonyPatch(typeof(GraphAPIClient), MethodType.Constructor, new[] { typeof(string), typeof(string), typeof(Action<HttpRequestHeaders>) })]
		private static void PostfixCtor(GraphAPIClient __instance)
		{
			var prevTimeout = __instance._client?.Timeout ?? TimeSpan.FromSeconds(100);
			__instance.SetField(nameof(GraphAPIClient._client), new HttpClient(new LoggingHttpHandler(new HttpClientHandler { UseCookies = false }))
			{
				Timeout = prevTimeout
			});
		}
	}
}