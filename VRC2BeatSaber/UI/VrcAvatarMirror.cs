using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using VRC2BeatSaber.Avatar;

namespace VRC2BeatSaber.UI
{
    /// <summary>
    /// Real 3D RenderTexture mirror placed beside the VRC2BeatSaber menu in VR.
    /// Shows a true horizontally-mirrored full-body reflection (including full head, ears,
    /// visor, PhysBones, and LipSync mouth!) while your VR HMD remains headless in 1st-person.
    /// Automatically disabled during gameplay (0 FPS cost in songs).
    /// Supports both Built-in RP (1.40.8) and Unity 6 URP RenderGraph (1.47.0+).
    /// </summary>
    public class VrcAvatarMirror : MonoBehaviour
    {
        public const string MirrorCameraName = "VRC2BS_MirrorCamera";
        private const int MirrorOnlyLayer = 30;
        private const int MirrorOnlyMask = 1 << MirrorOnlyLayer;

        private GameObject _mirrorRoot;
        private Camera _mirrorCam;
        private RenderTexture _renderTexture;
        private Material _mirrorMat;
        private Material _frameMat;
        private bool _isVisible;
        private bool _isSrp;
        private bool _srpHooksAttached;
        private bool _layersSwapped;

        private Transform _avatarTarget;
        private Renderer[] _cachedAvatarRenderers;
        private int[] _savedAvatarLayers;
        private bool _isMenuOpen;
        private bool _keepInMainMenu;
        private float _renderTimer;
        private float _renderInterval = 1f / 36f;
        private int _rtWidth = 1024;
        private int _rtHeight = 1536;
        private int _rtAntiAliasing = 2;

        public bool IsMirrorActive => _isVisible;

        public void ApplyQuality(string qualityPreset)
        {
            string q = (qualityPreset ?? "Haute").Trim();
            int w, h, aa;
            float hz;

            if (q.Equals("Basse", StringComparison.OrdinalIgnoreCase))
            {
                w = 512; h = 768; aa = 1; hz = 30f;
            }
            else if (q.Equals("Moyenne", StringComparison.OrdinalIgnoreCase))
            {
                w = 768; h = 1152; aa = 2; hz = 30f;
            }
            else if (q.Equals("Ultra", StringComparison.OrdinalIgnoreCase))
            {
                w = 1440; h = 2160; aa = 4; hz = 45f;
            }
            else // "Haute" (crisp default with avatar-only layer = very fast!)
            {
                w = 1024; h = 1536; aa = 2; hz = 36f;
            }

            // Unity 6 URP RenderGraph works most reliably with non-MSAA offscreen RenderTextures
            if (GraphicsSettings.currentRenderPipeline != null)
                aa = 1;

            _renderInterval = 1f / hz;
            if (w == _rtWidth && h == _rtHeight && aa == _rtAntiAliasing && _renderTexture != null)
                return;

            _rtWidth = w;
            _rtHeight = h;
            _rtAntiAliasing = aa;

            if (_mirrorRoot != null)
            {
                RebuildRenderTexture();
            }
        }

        private void RebuildRenderTexture()
        {
            if (_mirrorCam != null) _mirrorCam.targetTexture = null;
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }

            int depth = _isSrp ? 24 : 16;
            int aa = _isSrp ? 1 : _rtAntiAliasing;
            _renderTexture = new RenderTexture(_rtWidth, _rtHeight, depth, RenderTextureFormat.ARGB32)
            {
                name = "VRC2BS_MirrorRT",
                antiAliasing = aa,
                filterMode = FilterMode.Bilinear
            };
            _renderTexture.Create();

            if (_mirrorMat != null)
            {
                _mirrorMat.mainTexture = _renderTexture;
                if (_mirrorMat.HasProperty("_BaseMap"))
                    _mirrorMat.SetTexture("_BaseMap", _renderTexture);
            }
            if (_mirrorCam != null)
            {
                _mirrorCam.targetTexture = _renderTexture;
                _mirrorCam.allowMSAA = aa > 1;
            }
            _renderTimer = _renderInterval;
        }

        public void SetAvatarTarget(Transform avatarRoot)
        {
            RestoreAvatarLayers();
            _avatarTarget = avatarRoot;
            if (_avatarTarget != null)
            {
                _cachedAvatarRenderers = _avatarTarget.GetComponentsInChildren<Renderer>(true);
                _savedAvatarLayers = new int[_cachedAvatarRenderers.Length];
            }
            else
            {
                _cachedAvatarRenderers = null;
                _savedAvatarLayers = null;
            }
            UpdateVisibility();
        }

        public void SetMenuOpen(bool open)
        {
            _isMenuOpen = open;
            UpdateVisibility();
        }

        public void SetKeepInMainMenu(bool keep)
        {
            _keepInMainMenu = keep;
            UpdateVisibility();
        }

        public void ForceHideForGameplay()
        {
            _isMenuOpen = false;
            SetActiveInternal(false);
        }

        private void UpdateVisibility()
        {
            bool wantShow = (_isMenuOpen || _keepInMainMenu) && _avatarTarget != null;
            SetActiveInternal(wantShow);
        }

        private static void ConfigureToonMaterialAsUnlit(Material mat, float bloomAlpha)
        {
            if (mat == null || !mat.HasProperty("_BloomAlpha")) return;
            mat.SetFloat("_ShadowThreshold", -2.0f);
            mat.SetFloat("_ShadowSmoothness", 0.005f);
            mat.SetFloat("_MinLight", 1.0f);
            mat.SetFloat("_Brightness", 1.04f);
            mat.SetFloat("_BumpScale", 0f);
            mat.SetFloat("_RimIntensity", 0f);
            mat.SetFloat("_SpecularIntensity", 0f);
            mat.SetFloat("_EmissionStrength", 0f);
            mat.SetFloat("_AudioLinkEnabled", 0f);
            mat.SetFloat("_AlphaCutout", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_BloomAlpha", bloomAlpha);
        }

        private static void ConfigureUrpAdditionalCameraData(Camera cam)
        {
            if (cam == null) return;
            try
            {
                Type uacdType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
                if (uacdType == null) return;

                Component uacd = cam.GetComponent(uacdType) ?? cam.gameObject.AddComponent(uacdType);
                if (uacd == null) return;

                void SetProp(string name, object val)
                {
                    var prop = uacdType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                    if (prop != null && prop.CanWrite)
                    {
                        try
                        {
                            if (prop.PropertyType.IsEnum && val is int iv)
                                prop.SetValue(uacd, Enum.ToObject(prop.PropertyType, iv));
                            else
                                prop.SetValue(uacd, val);
                        }
                        catch { }
                    }
                }

                SetProp("renderPostProcessing", false);
                SetProp("renderShadows", false);
                SetProp("stopNaN", false);
                SetProp("dithering", false);
                SetProp("antialiasing", 0);          // AntialiasingMode.None
                SetProp("requiresColorOption", 0);   // CameraOverrideOption.Off
                SetProp("requiresDepthOption", 0);   // CameraOverrideOption.Off
                SetProp("renderType", 0);            // CameraRenderType.Base
            }
            catch (Exception ex)
            {
                Plugin.Log?.Warn($"Mirror URP camera setup warning: {ex.Message}");
            }
        }

        private void EnsureCreated()
        {
            if (_mirrorRoot != null) return;

            _isSrp = GraphicsSettings.currentRenderPipeline != null;

            _mirrorRoot = new GameObject("[VRC2BS] MenuMirror");
            _mirrorRoot.transform.SetParent(transform, false);

            // Positioned to the right of the Beat Saber main menu panel, facing slightly toward the player
            _mirrorRoot.transform.position = new Vector3(2.10f, 1.32f, 2.25f);
            _mirrorRoot.transform.rotation = Quaternion.Euler(0f, 34f, 0f);

            // RenderTexture sized by active AvatarQuality preset (avatar-only layer 30 -> crisp & fast!)
            ApplyQuality(Configuration.PluginConfig.Instance?.AvatarQuality);
            int depth = _isSrp ? 24 : 16;
            int aa = _isSrp ? 1 : _rtAntiAliasing;
            _renderTexture = new RenderTexture(_rtWidth, _rtHeight, depth, RenderTextureFormat.ARGB32)
            {
                name = "VRC2BS_MirrorRT",
                antiAliasing = aa,
                filterMode = FilterMode.Bilinear
            };
            _renderTexture.Create();

            // On Unity 6 URP (Beat Saber 1.47+), prefer our embedded SRPDefaultUnlit VRCBS/BeatSaberToon shader
            // configured as pure unlit with _BloomAlpha = 0 so Beat Saber's alpha-bloom NEVER turns the mirror white!
            Shader urpToon = _isSrp ? AvatarLoader.GetUrpToonShader(Plugin.Log) : null;

            // Outer frame (dark sleek border)
            GameObject frame = GameObject.CreatePrimitive(PrimitiveType.Quad);
            frame.name = "MirrorFrame";
            frame.transform.SetParent(_mirrorRoot.transform, false);
            frame.transform.localPosition = new Vector3(0f, 0f, 0.015f);
            frame.transform.localScale = new Vector3(1.58f, 2.28f, 1f);
            DestroyCollider(frame);

            Shader unlitColor = _isSrp
                ? (urpToon ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"))
                : (Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"));
            _frameMat = new Material(unlitColor);
            Color frameCol = new Color(0.28f, 0.16f, 0.55f, 1f);
            if (_frameMat.HasProperty("_MainTex"))
                _frameMat.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (_frameMat.HasProperty("_BaseColor"))
                _frameMat.SetColor("_BaseColor", frameCol);
            if (_frameMat.HasProperty("_Color"))
                _frameMat.SetColor("_Color", frameCol);
            ConfigureToonMaterialAsUnlit(_frameMat, 0.06f);
            frame.GetComponent<MeshRenderer>().sharedMaterial = _frameMat;

            // Mirror surface quad (flipped X UV for true mirror reflection!)
            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "MirrorSurface";
            glass.transform.SetParent(_mirrorRoot.transform, false);
            glass.transform.localPosition = Vector3.zero;
            glass.transform.localScale = new Vector3(1.50f, 2.20f, 1f);
            DestroyCollider(glass);

            Shader unlitTex = _isSrp
                ? (urpToon ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"))
                : (Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"));
            _mirrorMat = new Material(unlitTex);
            _mirrorMat.mainTexture = _renderTexture;
            // Horizontal flip so raising your right hand reflects on the right like a real mirror!
            _mirrorMat.mainTextureScale = new Vector2(-1f, 1f);
            _mirrorMat.mainTextureOffset = new Vector2(1f, 0f);
            if (_mirrorMat.HasProperty("_Color"))
                _mirrorMat.SetColor("_Color", Color.white);
            if (_mirrorMat.HasProperty("_BaseMap"))
            {
                _mirrorMat.SetTexture("_BaseMap", _renderTexture);
                _mirrorMat.SetTextureScale("_BaseMap", new Vector2(-1f, 1f));
                _mirrorMat.SetTextureOffset("_BaseMap", new Vector2(1f, 0f));
            }
            if (_mirrorMat.HasProperty("_BaseColor"))
                _mirrorMat.SetColor("_BaseColor", Color.white);
            ConfigureToonMaterialAsUnlit(_mirrorMat, 0.0f);
            glass.GetComponent<MeshRenderer>().sharedMaterial = _mirrorMat;

            // Dedicated Mirror Camera
            GameObject camObj = new GameObject(MirrorCameraName);
            camObj.transform.SetParent(_mirrorRoot.transform, false);
            _mirrorCam = camObj.AddComponent<Camera>();
            _mirrorCam.targetTexture = _renderTexture;
            _mirrorCam.clearFlags = CameraClearFlags.SolidColor;
            _mirrorCam.backgroundColor = new Color(0.07f, 0.04f, 0.14f, 1f);
            _mirrorCam.fieldOfView = 46f;
            _mirrorCam.nearClipPlane = 0.10f;
            _mirrorCam.farClipPlane = 8f;
            _mirrorCam.stereoTargetEye = StereoTargetEyeMask.None;
            _mirrorCam.allowHDR = false;
            _mirrorCam.allowMSAA = aa > 1;
            _mirrorCam.useOcclusionCulling = false;
            _mirrorCam.depth = -10f;
            // Render ONLY the isolated avatar layer (zero Beat Saber environment / fog planes / UI occlusion!)
            _mirrorCam.cullingMask = MirrorOnlyMask;

            if (_isSrp)
            {
                ConfigureUrpAdditionalCameraData(_mirrorCam);
                AttachSrpHooks();
                _mirrorCam.enabled = false;
            }
            else
            {
                _mirrorCam.enabled = false; // Manual throttled Render() in LateUpdate on Built-in RP
            }

            Plugin.Log?.Info($"VRC2BS Mirror créé (SRP={_isSrp}, shader={unlitTex?.name ?? "null"}, RT={_rtWidth}x{_rtHeight} AA={aa})");
        }

        private void AttachSrpHooks()
        {
            if (_srpHooksAttached) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            _srpHooksAttached = true;
        }

        private void DetachSrpHooks()
        {
            if (!_srpHooksAttached) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            _srpHooksAttached = false;
            RestoreAvatarLayers();
        }

        private void SetActiveInternal(bool active)
        {
            if (active) EnsureCreated();
            _isVisible = active;
            _renderTimer = _renderInterval; // Render immediately on next frame
            if (_mirrorRoot != null)
                _mirrorRoot.SetActive(active);
            if (_mirrorCam != null)
                _mirrorCam.enabled = _isSrp && active && _avatarTarget != null;
            if (!active)
                RestoreAvatarLayers();
        }

        private void UpdateCameraTransform()
        {
            if (_mirrorCam == null || _avatarTarget == null) return;

            // Keep mirror camera cleanly framed on the avatar from the front (~2.5m away)
            // so the full body (feet on floor -> ears at top) fits inside the mirror!
            Vector3 avatarPos = _avatarTarget.position;
            Vector3 avatarFwd = _avatarTarget.forward;
            avatarFwd.y = 0f;
            if (avatarFwd.sqrMagnitude < 0.001f) avatarFwd = Vector3.forward;
            avatarFwd.Normalize();

            float scale = Mathf.Clamp(_avatarTarget.localScale.y, 0.5f, 2.0f);
            Vector3 lookCenter = avatarPos + Vector3.up * (0.98f * scale);
            Vector3 camPos = lookCenter + avatarFwd * (2.55f * scale) + Vector3.up * (0.08f * scale);

            _mirrorCam.transform.position = camPos;
            _mirrorCam.transform.LookAt(lookCenter, Vector3.up);
        }

        private void IsolateAvatarLayers()
        {
            if (_layersSwapped) return;
            var renderers = _cachedAvatarRenderers;
            var savedLayers = _savedAvatarLayers;
            if (renderers == null || savedLayers == null) return;

            int count = renderers.Length;
            for (int i = 0; i < count; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var go = r.gameObject;
                savedLayers[i] = go.layer;
                go.layer = MirrorOnlyLayer;
            }
            _layersSwapped = true;
        }

        private void RestoreAvatarLayers()
        {
            if (!_layersSwapped) return;
            var renderers = _cachedAvatarRenderers;
            var savedLayers = _savedAvatarLayers;
            _layersSwapped = false;
            if (renderers == null || savedLayers == null) return;

            int count = renderers.Length;
            for (int i = 0; i < count; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                r.gameObject.layer = savedLayers[i];
            }
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (cam != _mirrorCam || !_isVisible || _avatarTarget == null) return;
            UpdateCameraTransform();
            IsolateAvatarLayers();
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (cam != _mirrorCam) return;
            RestoreAvatarLayers();
        }

        private void LateUpdate()
        {
            if (!_isVisible || _mirrorCam == null || _avatarTarget == null) return;

            if (_isSrp)
            {
                // Under Unity 6 URP RenderGraph, let URP render _mirrorCam natively via its regular camera pass
                // (manual Camera.Render() bypasses RenderGraph and leaves the RenderTexture blank/white).
                UpdateCameraTransform();
                if (!_mirrorCam.enabled)
                    _mirrorCam.enabled = true;
                return;
            }

            _renderTimer += Time.unscaledDeltaTime;
            if (_renderTimer < _renderInterval) return;
            _renderTimer = 0f;

            UpdateCameraTransform();

            try
            {
                IsolateAvatarLayers();
                _mirrorCam.Render();
            }
            finally
            {
                RestoreAvatarLayers();
            }
        }

        private static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
        }

        private void OnDisable()
        {
            RestoreAvatarLayers();
        }

        private void OnDestroy()
        {
            DetachSrpHooks();
            if (_mirrorCam != null) _mirrorCam.targetTexture = null;
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
            }
            if (_mirrorMat != null) Destroy(_mirrorMat);
            if (_frameMat != null) Destroy(_frameMat);
            if (_mirrorRoot != null) Destroy(_mirrorRoot);
        }
    }
}
