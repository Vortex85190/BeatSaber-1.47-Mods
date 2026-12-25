using BGNet.Core.GameLift;
using IPA.Utilities;
using MultiplayerCore.Patchers;
using Newtonsoft.Json;
using OculusStudios.MetaNetworking.Utils;
using OculusStudios.Platform.Core;
using SiraUtil.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MultiplayerCore.Objects
{
	public class CustomPlayerSessionProvider : GameLiftPlayerSessionProvider, IGameLiftPlayerSessionProvider
	{
		[Serializable]
		private readonly struct CustomGetMultiplayerInstanceRequest
		{
			[JsonProperty("version")]
			public readonly string version;

			[JsonProperty("service_environment")]
			public readonly ServiceEnvironment serviceEnvironment;

			[JsonProperty("user_id")]
			public readonly string userId;

			[JsonProperty("beatmap_level_selection_mask")]
			public readonly BeatmapLevelSelectionMask beatmapLevelSelectionMask;

			[JsonProperty("gameplay_server_configuration")]
			public readonly GameplayServerConfiguration gameplayServerConfiguration;

			[JsonProperty("platform")]
			public readonly AuthenticationToken.PlatformType platform;

			[JsonProperty("auth_user_id")]
			public readonly string? authUserId;

			[JsonProperty("single_use_auth_token")]
			public readonly string? singleUseAuthToken;

			[JsonProperty("private_game_secret")]
			public readonly string? privateGameSecret;

			[JsonProperty("private_game_code")]
			public readonly string? privateGameCode;

			[JsonProperty("gamelift_region_latencies")]
			public readonly Dictionary<string, long>? gameliftRegionLatencies;

			[JsonProperty("ticket_id")]
			public readonly string? ticketId;

			[JsonProperty("placement_id")]
			public readonly string? placementId;

			[JsonProperty("custom_location")]
			public readonly string? customLocation;

			public CustomGetMultiplayerInstanceRequest(
				string version,
				ServiceEnvironment serviceEnvironment,
				string userId,
				BeatmapLevelSelectionMask beatmapLevelSelectionMask,
				GameplayServerConfiguration gameplayServerConfiguration,
				AuthenticationToken.PlatformType platform,
				string? authUserId,
				string? singleUseAuthToken,
				string? privateGameSecret,
				string? privateGameCode,
				Dictionary<string, long>? gameliftRegionLatencies,
				string? ticketId,
				string? placementId,
				string? customLocation = null)
			{
				this.version = version;
				this.serviceEnvironment = serviceEnvironment;
				this.userId = userId;
				this.beatmapLevelSelectionMask = beatmapLevelSelectionMask;
				this.gameplayServerConfiguration = gameplayServerConfiguration;
				this.platform = platform;
				this.authUserId = authUserId;
				this.singleUseAuthToken = singleUseAuthToken;
				this.privateGameSecret = privateGameSecret;
				this.privateGameCode = privateGameCode;
				this.gameliftRegionLatencies = gameliftRegionLatencies;
				this.ticketId = ticketId;
				this.placementId = placementId;
				this.customLocation = customLocation;
			}
		}

		internal NetworkConfigPatcher? _customNetconfig;
		private readonly IMetaApiUserAgentProvider _metaApiUserAgentProvider;
		private readonly SiraLog _logger;
		public CustomPlayerSessionProvider(INetworkConfig networkConfig, IMultiplayerStatusModel multiplayerStatusModel, IMetaApiUserAgentProvider metaApiUserAgentProvider, SiraLog logger) : base(networkConfig, multiplayerStatusModel, metaApiUserAgentProvider)
		{
			_metaApiUserAgentProvider = metaApiUserAgentProvider;
			_logger = logger;
		}

		private async Task<(string? authUserId, string? singleUseAuthToken, AuthenticationToken.PlatformType platform)> GetSingleUsePlatformAuthAsync(IAuthenticationTokenProvider authenticationTokenProvider)
		{
			string? authUserId = null;
			string? singleUseToken = null;
			AuthenticationToken.PlatformType platformType = authenticationTokenProvider.platformType;

			if (authenticationTokenProvider is PlatformAuthenticationTokenProvider patp)
			{
				try
				{
					var platform = patp.GetField<IPlatform, PlatformAuthenticationTokenProvider>("_platform");
					var rawUserId = patp.GetField<string, PlatformAuthenticationTokenProvider>("_userId");
					authUserId = !string.IsNullOrEmpty(rawUserId) ? rawUserId : platform?.user?.userId.ToString();
					if (platform?.user != null)
					{
						singleUseToken = await platform.user.GetAccessTokenAsync();
						_logger.Debug($"Got platform single-use access token (userId={authUserId}, len={singleUseToken?.Length ?? 0}, platform={platformType})");
					}
				}
				catch (Exception ex)
				{
					_logger.Warn($"Failed to get platform single-use access token: {ex.Message}");
				}
			}

			if (string.IsNullOrWhiteSpace(singleUseToken))
			{
				_logger.Warn("Single-use access token was empty, using fallback dummy auth token.");
				singleUseToken = Patches.PlatformAuthenticationTokenProviderPatch.DummyAuth;
			}

			return (authUserId, singleUseToken, platformType);
		}

		public new async Task<PlayerSessionInfo> GetGameLiftPlayerSessionInfo(IAuthenticationTokenProvider authenticationTokenProvider, string userId, BeatmapLevelSelectionMask beatmapLevelSelectionMask, GameplayServerConfiguration gameplayServerConfiguration, string secret, string code, CancellationToken cancellationToken)
		{
			Stopwatch stopwatch = new Stopwatch();
			stopwatch.Start();
			string? ticketId = null;
			string? placementId = null;
			string graphAPIAccessToken = _networkConfig.graphAccessToken;
			AuthenticationToken.PlatformType userPlatform = authenticationTokenProvider.platformType;
			bool isOverridingApi = _customNetconfig != null && _customNetconfig.IsOverridingApi;

			XPlatformAccessTokenData xPlatformAccessToken = await GetXPlatformAccessToken(authenticationTokenProvider, cancellationToken);
			if (xPlatformAccessToken.IsValid())
			{
				userPlatform = authenticationTokenProvider.GetTokenPlatform(xPlatformAccessToken.platformEnvironment);
				graphAPIAccessToken = xPlatformAccessToken.token;
			}

			try
			{
				int numAttempts = 0;
				while (stopwatch.ElapsedMilliseconds < 120000 && !cancellationToken.IsCancellationRequested)
				{
					string? authUserId = null;
					string? singleUseAuthToken = null;
					if (isOverridingApi)
					{
						var singleUse = await GetSingleUsePlatformAuthAsync(authenticationTokenProvider);
						authUserId = singleUse.authUserId;
						singleUseAuthToken = singleUse.singleUseAuthToken;
						userPlatform = singleUse.platform;
					}

					GetMultiplayerInstanceResponse getMatchmakingInstanceResponse;
					try
					{
						numAttempts++;
						if (isOverridingApi)
						{
							getMatchmakingInstanceResponse = await _graphAPIClient.Post<CustomGetMultiplayerInstanceRequest, GetMultiplayerInstanceResponse>(
								"beat_saber_get_multiplayer_instance",
								graphAPIAccessToken,
								new CustomGetMultiplayerInstanceRequest(Application.version, _networkConfig.serviceEnvironment, userId, beatmapLevelSelectionMask, gameplayServerConfiguration, userPlatform, authUserId, singleUseAuthToken, secret, code, GetAverageLatencies(), ticketId, placementId, _networkConfig.customLocation),
								default(GraphAPIClient.PostOptions),
								cancellationToken);
						}
						else
						{
							getMatchmakingInstanceResponse = await _graphAPIClient.Post<GetMultiplayerInstanceRequest, GetMultiplayerInstanceResponse>(
								"beat_saber_get_multiplayer_instance",
								graphAPIAccessToken,
								new GetMultiplayerInstanceRequest(Application.version, _networkConfig.serviceEnvironment, userId, beatmapLevelSelectionMask, gameplayServerConfiguration, userPlatform, secret, code, GetAverageLatencies(), ticketId, placementId, _networkConfig.customLocation),
								default(GraphAPIClient.PostOptions),
								cancellationToken);
						}
					}
					catch (ConnectionFailedException ex) when (numAttempts <= 1 && ex.reason == ConnectionFailedReason.AuthenticationFailed)
					{
						xPlatformAccessToken = await GetXPlatformAccessToken(authenticationTokenProvider, cancellationToken, skipCache: true);
						if (xPlatformAccessToken.IsValid())
						{
							userPlatform = authenticationTokenProvider.GetTokenPlatform(xPlatformAccessToken.platformEnvironment);
							graphAPIAccessToken = xPlatformAccessToken.token;
						}

						continue;
					}

					if (getMatchmakingInstanceResponse.errorCode != 0 && getMatchmakingInstanceResponse.errorCode != MultiplayerPlacementErrorCode.RequestTimeout)
					{
						throw new ConnectionFailedException(getMatchmakingInstanceResponse.errorCode.ToConnectionFailedReason());
					}

					if (getMatchmakingInstanceResponse.playerSessionInfo != null && !string.IsNullOrEmpty(getMatchmakingInstanceResponse.playerSessionInfo.gameSessionId) && !string.IsNullOrEmpty(getMatchmakingInstanceResponse.playerSessionInfo.playerSessionId))
					{
						return getMatchmakingInstanceResponse.playerSessionInfo;
					}

					if (string.IsNullOrEmpty(getMatchmakingInstanceResponse.ticketId) && string.IsNullOrEmpty(getMatchmakingInstanceResponse.placementId))
					{
						throw new ConnectionFailedException(ConnectionFailedReason.Timeout);
					}

					ticketId = getMatchmakingInstanceResponse.ticketId;
					placementId = getMatchmakingInstanceResponse.placementId;
					if (getMatchmakingInstanceResponse.pollIntervalMs > 0)
					{
						await Task.Delay(getMatchmakingInstanceResponse.pollIntervalMs, cancellationToken);
					}
				}
			}
			catch (TaskCanceledException)
			{
			}

			if (!cancellationToken.IsCancellationRequested)
			{
				throw new ConnectionFailedException(ConnectionFailedReason.FailedToFindMatch);
			}

			if (!string.IsNullOrEmpty(ticketId) || !string.IsNullOrEmpty(placementId))
			{
				try
				{
					CancellationToken token = new CancellationTokenSource(TimeSpan.FromSeconds(5.0)).Token;
					if (isOverridingApi)
					{
						var singleUse = await GetSingleUsePlatformAuthAsync(authenticationTokenProvider);
						await _graphAPIClient.Post<CustomGetMultiplayerInstanceRequest, GetMultiplayerInstanceResponse>(
							"beat_saber_multiplayer_cancel_matchmaking_ticket",
							graphAPIAccessToken,
							new CustomGetMultiplayerInstanceRequest(Application.version, _networkConfig.serviceEnvironment, userId, beatmapLevelSelectionMask, gameplayServerConfiguration, singleUse.platform, singleUse.authUserId, singleUse.singleUseAuthToken, secret, code, GetAverageLatencies(), ticketId, placementId, _networkConfig.customLocation),
							default(GraphAPIClient.PostOptions),
							token);
					}
					else
					{
						await _graphAPIClient.Post<GetMultiplayerInstanceRequest, GetMultiplayerInstanceResponse>(
							"beat_saber_multiplayer_cancel_matchmaking_ticket",
							graphAPIAccessToken,
							new GetMultiplayerInstanceRequest(Application.version, _networkConfig.serviceEnvironment, userId, beatmapLevelSelectionMask, gameplayServerConfiguration, userPlatform, secret, code, GetAverageLatencies(), ticketId, placementId, _networkConfig.customLocation),
							default(GraphAPIClient.PostOptions),
							token);
					}
				}
				catch
				{
				}
			}

			throw new TaskCanceledException("Cancelled Request");
		}


		internal void UpdateServer()
		{
			GameLiftPlayerSessionProvider instance = this;
			instance.SetField(nameof(_graphAPIClient), new GraphAPIClient(_networkConfig.graphApiBaseUrl, _networkConfig.graphAccessToken, _metaApiUserAgentProvider.SetHeader));
			GetMultiplayerStatusData();
		}


	}
}
