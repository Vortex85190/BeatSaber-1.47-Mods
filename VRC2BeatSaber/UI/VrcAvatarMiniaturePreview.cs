using UnityEngine;
using UnityEngine.Rendering;
using VRC2BeatSaber.Avatar;

namespace VRC2BeatSaber.UI
{
    /// <summary>
    /// Displays a slowly rotating miniature T-Pose preview of the selected avatar
    /// on a sleek pedestal beside the VRC2BeatSaber menu in Beat Saber.
    /// Automatically hidden when closing the mod menu or entering gameplay (0 FPS cost in songs).
    /// </summary>
    public class VrcAvatarMiniaturePreview : MonoBehaviour
    {
        private GameObject _pedestalRoot;
        private GameObject _previewContainer;
        private GameObject _previewAvatar;
        private Material _pedestalMat;
        private bool _isMenuOpen;
        private string _currentAvatarFile;

        public void SetMenuOpen(bool open, LoadedAvatarInstance activeAvatar)
        {
            _isMenuOpen = open;
            if (!open)
            {
                if (_pedestalRoot != null) _pedestalRoot.SetActive(false);
                return;
            }

            EnsurePedestal();
            _pedestalRoot.SetActive(true);
            RefreshPreview(activeAvatar);
        }

        public void ClearPreview()
        {
            ClearPreviewAvatar();
        }

        public void RefreshPreview(LoadedAvatarInstance activeAvatar, bool forceRebuild = false)
        {
            if (!_isMenuOpen) return;

            string file = activeAvatar?.Entry?.FileName ?? "";
            if (!forceRebuild && file == _currentAvatarFile && _previewAvatar != null)
                return;

            ClearPreviewAvatar();
            _currentAvatarFile = file;

            if (activeAvatar == null || activeAvatar.Bundle == null)
                return;

            try
            {
                EnsurePedestal();

                GameObject prefab = null;
                if (!string.IsNullOrEmpty(activeAvatar.Manifest?.prefabAssetName))
                    prefab = activeAvatar.Bundle.LoadAsset<GameObject>(activeAvatar.Manifest.prefabAssetName);
                if (prefab == null)
                {
                    var all = activeAvatar.Bundle.LoadAllAssets<GameObject>();
                    if (all != null && all.Length > 0) prefab = all[0];
                }
                if (prefab == null) return;

                _previewAvatar = Instantiate(prefab, _previewContainer.transform, false);
                _previewAvatar.name = "[VRC2BS] MiniatureTPose";

                // Apply the exact same runtime clothing/bag self-healing & URP shader repair as the live avatar
                AvatarLoader.RebindDuplicateClothingArmatures(_previewAvatar.transform, activeAvatar.Manifest);
                AvatarLoader.VerifyAndRepairShaders(_previewAvatar, Plugin.Log);

                // Disable Animator so it stays in crisp T-Pose
                foreach (var anim in _previewAvatar.GetComponentsInChildren<Animator>(true))
                    anim.enabled = false;

                // Optimize preview renderers for low GPU cost in VR menu
                foreach (var r in _previewAvatar.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = true;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    if (r is SkinnedMeshRenderer smr)
                    {
                        smr.quality = SkinQuality.Bone2;
                        smr.updateWhenOffscreen = false;
                    }
                }

                // Normalize height to ~0.72m tall so any avatar (short or tall) fits nicely on the pedestal
                float srcHeight = Mathf.Max(0.5f, activeAvatar.Manifest?.avatarHeight ?? 1.65f);
                float miniScale = 0.72f / srcHeight;
                _previewAvatar.transform.localScale = Vector3.one * miniScale;
                _previewAvatar.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                // Ground the miniature cleanly onto the top of the pedestal
                float minLocalY = 0f;
                bool foundBounds = false;
                foreach (var r in _previewAvatar.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    float ly = _previewContainer.transform.InverseTransformPoint(r.bounds.min).y;
                    if (!foundBounds || ly < minLocalY)
                    {
                        minLocalY = ly;
                        foundBounds = true;
                    }
                }
                _previewAvatar.transform.localPosition = new Vector3(0f, foundBounds ? -minLocalY : 0f, 0f);
            }
            catch (System.Exception ex)
            {
                Plugin.Log?.Warn($"Miniature T-Pose ignorée : {ex.Message}");
            }
        }

        public void ForceHideForGameplay()
        {
            _isMenuOpen = false;
            if (_pedestalRoot != null) _pedestalRoot.SetActive(false);
        }

        private void EnsurePedestal()
        {
            if (_pedestalRoot != null) return;

            _pedestalRoot = new GameObject("[VRC2BS] MiniaturePedestal");
            _pedestalRoot.transform.SetParent(transform, false);
            // Placed cleanly to the left of the menu panel so it never blocks UI buttons or the right-hand Mirror!
            _pedestalRoot.transform.position = new Vector3(-1.75f, 0.92f, 2.15f);
            _pedestalRoot.transform.rotation = Quaternion.Euler(0f, -24f, 0f);

            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "PedestalDisc";
            disc.transform.SetParent(_pedestalRoot.transform, false);
            disc.transform.localPosition = new Vector3(0f, -0.025f, 0f);
            disc.transform.localScale = new Vector3(0.62f, 0.025f, 0.62f);
            var col = disc.GetComponent<Collider>();
            if (col != null) Destroy(col);

            bool isSrp = GraphicsSettings.currentRenderPipeline != null;
            Shader sh = isSrp
                ? (AvatarLoader.GetUrpToonShader(Plugin.Log) ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"))
                : (Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"));
            _pedestalMat = new Material(sh);
            Color pedCol = new Color(0.24f, 0.14f, 0.48f, 1f);
            if (_pedestalMat.HasProperty("_MainTex"))
                _pedestalMat.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (_pedestalMat.HasProperty("_BaseColor"))
                _pedestalMat.SetColor("_BaseColor", pedCol);
            if (_pedestalMat.HasProperty("_Color"))
                _pedestalMat.SetColor("_Color", pedCol);
            if (_pedestalMat.HasProperty("_BloomAlpha"))
            {
                _pedestalMat.SetFloat("_ShadowThreshold", -2.0f);
                _pedestalMat.SetFloat("_ShadowSmoothness", 0.005f);
                _pedestalMat.SetFloat("_MinLight", 1.0f);
                _pedestalMat.SetFloat("_Brightness", 1.04f);
                _pedestalMat.SetFloat("_BumpScale", 0f);
                _pedestalMat.SetFloat("_RimIntensity", 0f);
                _pedestalMat.SetFloat("_SpecularIntensity", 0f);
                _pedestalMat.SetFloat("_EmissionStrength", 0f);
                _pedestalMat.SetFloat("_AudioLinkEnabled", 0f);
                _pedestalMat.SetFloat("_BloomAlpha", 0.05f);
            }
            disc.GetComponent<MeshRenderer>().sharedMaterial = _pedestalMat;

            _previewContainer = new GameObject("PreviewPivot");
            _previewContainer.transform.SetParent(_pedestalRoot.transform, false);
            _previewContainer.transform.localPosition = Vector3.zero;
        }

        private void Update()
        {
            if (_isMenuOpen && _previewContainer != null && _previewAvatar != null)
            {
                _previewContainer.transform.Rotate(0f, 24f * Time.unscaledDeltaTime, 0f, Space.Self);
            }
        }

        private void ClearPreviewAvatar()
        {
            if (_previewAvatar != null)
            {
                Destroy(_previewAvatar);
                _previewAvatar = null;
            }
            _currentAvatarFile = null;
        }

        private void OnDestroy()
        {
            ClearPreviewAvatar();
            if (_pedestalMat != null) Destroy(_pedestalMat);
            if (_pedestalRoot != null) Destroy(_pedestalRoot);
        }
    }
}
