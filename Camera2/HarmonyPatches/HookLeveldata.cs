using Camera2.Utils;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Camera2.HarmonyPatches {
	[HarmonyPatch]
	static class HookLeveldata {
		public static BeatmapLevel beatmapLevel;
		public static GameplayModifiers gameplayModifiers;
		public static bool is360Level = false;
		public static bool isModdedMap = false;
		public static bool isWallMap = false;

		[HarmonyTargetMethods]
		static IEnumerable<MethodBase> TargetMethods() {
			var found = new List<MethodBase>();

			foreach(var typeName in new[] {
				"StandardLevelScenesTransitionSetupData",
				"MissionLevelScenesTransitionSetupData",
				"MultiplayerLevelScenesTransitionSetupData"
			}) {
				var type = AccessTools.TypeByName(typeName);

				if(type == null)
					continue;

				foreach(var m in AccessTools.GetDeclaredMethods(type))
					if(m.Name == "Init")
						found.Add(m);
			}

			if(found.Count == 0)
				LogCandidates();

			return found;
		}

		// Diagnostic : liste les classes du jeu qui pourraient avoir remplacé les anciennes
		static void LogCandidates() {
			try {
				foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()) {
					Type[] types;
					try {
						types = asm.GetTypes();
					} catch(ReflectionTypeLoadException e) {
						types = e.Types.Where(t => t != null).ToArray();
					} catch(Exception) {
						continue;
					}

					foreach(var t in types) {
						if(!t.Name.Contains("TransitionSetupData"))
							continue;

						var inits = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
							.Where(m => m.Name.StartsWith("Init"))
							.Select(m => m.Name + "(" + string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name)) + ")");

						Plugin.Log.Info($"Camera2 candidate: {t.FullName} [{asm.GetName().Name}] {string.Join(" | ", inits)}");
					}
				}
			} catch(Exception ex) {
				Plugin.Log.Warn("Camera2: candidate scan failed: " + ex.Message);
			}
		}

		[HarmonyPostfix]
		static void Postfix(BeatmapKey beatmapKey, BeatmapLevel beatmapLevel, GameplayModifiers gameplayModifiers) {
#if DEBUG
			Plugin.Log.Info("Got level data!");
#endif
			HookLeveldata.beatmapLevel = beatmapLevel;
			HookLeveldata.gameplayModifiers = gameplayModifiers;

			isModdedMap = ModMapUtil.IsModdedMap(beatmapKey);
			is360Level = Is360(beatmapKey);
			isWallMap = ModMapUtil.IsProbablyWallmap(beatmapKey);
		}

		static bool Is360(BeatmapKey beatmapKey) {
			try {
				const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
				object key = beatmapKey;
				object characteristic = null;

				foreach(var field in typeof(BeatmapKey).GetFields(flags)) {
					if(field.FieldType.Name.Contains("BeatmapCharacteristic")) {
						characteristic = field.GetValue(key);
						break;
					}
				}

				if(characteristic == null) {
					foreach(var prop in typeof(BeatmapKey).GetProperties(flags)) {
						if(prop.GetIndexParameters().Length == 0 && prop.PropertyType.Name.Contains("BeatmapCharacteristic")) {
							characteristic = prop.GetValue(key);
							break;
						}
					}
				}

				if(characteristic == null)
					return false;

				var ct = characteristic.GetType();
				var value = ct.GetField("containsRotationEvents", flags)?.GetValue(characteristic)
					?? ct.GetProperty("containsRotationEvents", flags)?.GetValue(characteristic);

				return value is bool b && b;
			} catch(Exception) {
				return false;
			}
		}

		internal static void Reset() {
			is360Level = isModdedMap = isWallMap = false;
			beatmapLevel = null;
		}
	}
}