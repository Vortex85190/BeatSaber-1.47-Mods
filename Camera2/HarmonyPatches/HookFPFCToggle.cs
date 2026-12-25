using Camera2.Managers;
using HarmonyLib;
using IPA.Loader;
using IPA.Utilities;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Camera2.HarmonyPatches {
	[HarmonyPatch]
	static class HookFPFCToggle {
		public static Transform fpfcTransform { get; private set; } = null;
		public static bool isInFPFC => toggledIntoFPFC && fpfcTransform && fpfcTransform.gameObject && fpfcTransform.gameObject.activeInHierarchy;
		static bool toggledIntoFPFC = false;

		public static bool foundSiraToggle { get; private set; } = false;
		static PropertyInfo FIELD_SimpleCameraController_AllowInput = null;

		public static void SetFPFCActive(Transform transform, bool isActive = true) {
			fpfcTransform = transform;
			toggledIntoFPFC = isActive;

			try {
				if(ScenesManager.settings != null)
					ScenesManager.ActiveSceneChanged();
			} catch { }
		}

		public static void EnsureDetectedOnInit() {
			if(isInFPFC) return;
			try {
				var ccType = SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController");
				if(ccType == null) return;
				var activeControllers = Resources.FindObjectsOfTypeAll(ccType);
				foreach(var obj in activeControllers) {
					if(obj is MonoBehaviour mb && mb != null && mb.isActiveAndEnabled && mb.gameObject.activeInHierarchy) {
						fpfcTransform = mb.transform;
						toggledIntoFPFC = true;
						foundSiraToggle = true;
						Plugin.Log.Info($"Camera2: Detected active SiraUtil 3.5 FPFC CameraController on '{mb.gameObject.name}'");
						return;
					}
				}
			} catch { }
		}

		static void Postfix(MonoBehaviour __instance) {
			var allowInput = true;

			if(__instance.transform == fpfcTransform) {
				if(FIELD_SimpleCameraController_AllowInput != null)
					allowInput = (bool)FIELD_SimpleCameraController_AllowInput.GetValue(__instance);

				if(allowInput == toggledIntoFPFC)
					return;
			}

#if DEBUG
			Plugin.Log.Info(string.Format("HookSiraFPFCToggle: SimpleCameraController.AllowInput => {0}", allowInput));
#endif
			SetFPFCActive(__instance.transform, allowInput);
		}

		static PluginMetadata SiraUtilSimpleCameraController = PluginManager.GetPluginFromId("SiraUtil");
		//TODO: remove next version
		public static readonly bool isSiraSettingLocalPostionYes = SiraUtilSimpleCameraController != null && SiraUtilSimpleCameraController.HVersion > new Hive.Versioning.Version("3.0.5");

        static bool Prepare() {
			var type = SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.SimpleCameraController");
			return type != null
				&& type.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance) != null
				&& type.GetProperty("AllowInput") != null;
		}

		static MethodBase TargetMethod() {
          var x = SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.SimpleCameraController");

			var y = x?.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
			FIELD_SimpleCameraController_AllowInput = x?.GetProperty("AllowInput");

			foundSiraToggle = y != null && FIELD_SimpleCameraController_AllowInput != null;

			if(!foundSiraToggle)
				return null;

			return y;
		}

		[HarmonyPatch(typeof(FirstPersonFlyingController), nameof(FirstPersonFlyingController.OnEnable))]
		static class HookBasegameFPFC {
			static void Postfix(Transform ____camera) {
				if(!foundSiraToggle && ____camera != null)
					SetFPFCActive(____camera.transform);
			}
		}

		// SiraUtil 3.5+ (Beat Saber 1.47.0 / Unity 6) replaced SimpleCameraController with CameraController (Activate/Deactivate)
		[HarmonyPatch]
		static class HookSira35FPFCActivate {
			static bool Prepare() {
				var type = SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController");
				if(type == null) return false;
				var m = type.GetMethod("Activate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
				if(m != null) foundSiraToggle = true;
				return m != null;
			}
			static MethodBase TargetMethod() =>
				SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController")
					?.GetMethod("Activate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			static void Postfix(MonoBehaviour __instance) {
				if(__instance != null)
					SetFPFCActive(__instance.transform, true);
			}
			static Exception Cleanup(Exception ex) => null;
		}

		[HarmonyPatch]
		static class HookSira35FPFCDeactivate {
			static bool Prepare() {
				var type = SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController");
				return type?.GetMethod("Deactivate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null;
			}
			static MethodBase TargetMethod() =>
				SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController")
					?.GetMethod("Deactivate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			static void Postfix(MonoBehaviour __instance) {
				if(__instance != null && __instance.transform == fpfcTransform)
					SetFPFCActive(__instance.transform, false);
			}
			static Exception Cleanup(Exception ex) => null;
		}

		[HarmonyPatch]
		static class HookSira35FPFCDisable {
			static bool Prepare() {
				var type = SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController");
				return type?.GetMethod("OnDisable", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null;
			}
			static MethodBase TargetMethod() =>
				SiraUtilSimpleCameraController?.Assembly.GetType("SiraUtil.Tools.FPFC.CameraController")
					?.GetMethod("OnDisable", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			static void Postfix(MonoBehaviour __instance) {
				if(__instance != null && __instance.transform == fpfcTransform)
					SetFPFCActive(__instance.transform, false);
			}
			static Exception Cleanup(Exception ex) => null;
		}

		static Exception Cleanup(Exception ex) => null;
	}

//	[HarmonyPatch]
//	static class HookFPFCToggle {
//		public static FirstPersonFlyingController instance { get; private set; }
//		public static Transform fpfcTransform { get; private set; }
//		public static bool isInFPFC => instance != null;

//		public const bool foundSiraToggle = true;
//		public static void SetFPFCActive(Transform t, bool x) { }

//		static void Postfix(FirstPersonFlyingController __instance, Camera ____camera) {
//#if DEBUG
//			Plugin.Log.Info("FPFC was activated, disabling its camera");
//#endif
//			instance = __instance;
//			fpfcTransform = ____camera.transform;

//			/*
//			 * If I straight up disable the Camera, and theres only the FPFC camera, Camera.main
//			 * becomes null (Since Cam2 cameras are also disabled) and this will cause all sorts
//			 * of funny issues with some other plugins, so I'll just make it so the cam has to
//			 * pretty much render nothing
//			 */
//			if(CamManager.baseCullingMask == 0)
//				CamManager.baseCullingMask = ____camera.cullingMask;

//			____camera.cullingMask = 0;

//			ScenesManager.ActiveSceneChanged();
//		}

//		[HarmonyTargetMethods]
//		static IEnumerable<MethodBase> TargetMethods() {
//			yield return AccessTools.Method(typeof(FirstPersonFlyingController), "Start");
//			yield return AccessTools.Method(typeof(FirstPersonFlyingController), "OnEnable");
//		}

//		[HarmonyPatch(typeof(FirstPersonFlyingController), "OnDisable")]
//		class HookFPFCOff {
//			static void Postfix(FirstPersonFlyingController __instance, Camera ____camera) {
//#if DEBUG
//				Plugin.Log.Info("FirstPersonFlyingController.OnDisable()");
//#endif
//				instance = null;
//				// Not null-ing this as its probably still a valid handle and can be useful in places
//				//cameraInstance = null;

//				ScenesManager.ActiveSceneChanged();
//			}
//		}
//	}
}