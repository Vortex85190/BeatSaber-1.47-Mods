using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AssetBundleLoadingTools.Models.Shaders;
using AssetBundleLoadingTools.Utilities;
using CustomSaber;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace SabersCore.Utilities.Common;

internal class ShaderRepairUtils
{
    private static Material? nativeTrailMaterial;
    private static Shader? nativeTrailShader;
    private static bool nativeTrailHasMainTex;
    private static Shader? nativeBladeShader;
    private static bool nativeBladeHasMainTex;
    private static bool loggedNativeShaders;

    private static bool urpBundleLoaded;
    private static AssetBundle? urpShaderBundle;
    private static readonly Dictionary<string, Shader> urpShaders = new(StringComparer.OrdinalIgnoreCase);

    private static void EnsureUrpShadersLoaded()
    {
        if (urpBundleLoaded) return;
        urpBundleLoaded = true;

        try
        {
            var asm = Assembly.GetExecutingAssembly();
            string? resName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("saberscore_urp_shaders.bundle", StringComparison.OrdinalIgnoreCase));
            if (resName == null)
            {
                Plugin.Log.Warn("Embedded resource 'saberscore_urp_shaders.bundle' not found.");
                return;
            }

            using Stream? stream = asm.GetManifestResourceStream(resName);
            if (stream == null) return;

            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            urpShaderBundle = AssetBundle.LoadFromMemory(ms.ToArray());
            if (urpShaderBundle == null)
            {
                Plugin.Log.Error("Failed to load embedded saberscore_urp_shaders.bundle!");
                return;
            }

            foreach (var sh in urpShaderBundle.LoadAllAssets<Shader>())
            {
                if (sh != null && sh.isSupported)
                {
                    urpShaders[sh.name] = sh;
                }
            }

            Plugin.Log.Info($"Loaded {urpShaders.Count} embedded URP saber/trail shaders: [{string.Join(", ", urpShaders.Keys)}]");
        }
        catch (Exception ex)
        {
            Plugin.Log.Error($"Error loading embedded URP shader bundle: {ex}");
        }
    }

    private static Shader? GetUrpShader(string name)
    {
        EnsureUrpShadersLoaded();
        return urpShaders.TryGetValue(name, out var s) && s != null && s.isSupported ? s : null;
    }

    public static void RegisterNativeBeatSaberShaders(GameObject? saberModelPrefab, SaberTrailRenderer? trailRendererPrefab)
    {
        if (trailRendererPrefab != null)
        {
            var mr = trailRendererPrefab.GetComponent<MeshRenderer>();
            var mat = mr != null ? mr.sharedMaterial : null;
            if (mat != null && mat.shader != null && mat.shader.isSupported)
            {
                nativeTrailMaterial = mat;
                nativeTrailShader = mat.shader;
                nativeTrailHasMainTex = mat.HasProperty("_MainTex");
            }
        }

        if (saberModelPrefab != null)
        {
            Material? bestBladeMat = null;
            foreach (var r in saberModelPrefab.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat == null || mat.shader == null || !mat.shader.isSupported) continue;
                    string rName = r.name ?? string.Empty;
                    string sName = mat.shader.name ?? string.Empty;
                    bool looksLikeBlade = rName.IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0
                        || sName.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) >= 0
                        || sName.IndexOf("Saber", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (looksLikeBlade && (mat.HasProperty(MaterialProperties.Color) || mat.HasProperty(MaterialProperties.BaseColor)))
                    {
                        bestBladeMat = mat;
                        break;
                    }
                    if (bestBladeMat == null && (mat.HasProperty(MaterialProperties.Color) || mat.HasProperty(MaterialProperties.BaseColor)))
                    {
                        bestBladeMat = mat;
                    }
                }
                if (bestBladeMat != null && bestBladeMat.shader.name.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) >= 0)
                    break;
            }

            if (bestBladeMat != null)
            {
                nativeBladeShader = bestBladeMat.shader;
                nativeBladeHasMainTex = bestBladeMat.HasProperty("_MainTex");
            }
        }

        if (!loggedNativeShaders)
        {
            loggedNativeShaders = true;
            string trailKw = nativeTrailMaterial != null ? string.Join(",", nativeTrailMaterial.shaderKeywords) : "";
            string trailTex = (nativeTrailMaterial != null && nativeTrailHasMainTex)
                ? (nativeTrailMaterial.GetTexture("_MainTex")?.name ?? "null")
                : "n/a";
            Plugin.Log.Info($"Native Beat Saber shaders: blade='{nativeBladeShader?.name ?? "null"}' (tex={nativeBladeHasMainTex}), trail='{nativeTrailShader?.name ?? "null"}' (tex={trailTex}, rq={nativeTrailMaterial?.renderQueue}, kw=[{trailKw}])");
        }
    }

    private struct OriginalMaterialSnapshot
    {
        public string ShaderName;
        public bool Colorable;
        public int RenderQueue;
        public bool HasBigTexPreview;
        public bool HasDisplaceTex;
        public bool HasMainTextureProp;
        public bool HasScreenspaceProp;
    }

    /// <summary>
    /// Uses AssetBundleLoadingTools plus embedded Unity 6 URP-compatible SRPDefaultUnlit shaders
    /// so custom sabers (including FireTrail V2 / Alyngs FireTrail V2 / FresnelAdvanced / N5KK7 / ScreenspaceDistortion)
    /// render faithfully AND support dynamic Beat Saber map/custom saber colors in Beat Saber 1.47.0+.
    /// </summary>
    public static async Task<ShaderReplacementInfo> RepairSaberShadersAsync(GameObject sabersObject)
    {
        var meshMaterials = ShaderRepair.GetMaterialsFromGameObjectRenderers(sabersObject);

        var trailMaterials = new HashSet<Material>();
        foreach (var t in sabersObject.GetComponentsInChildren<CustomTrail>(true))
        {
            if (t != null && t.TrailMaterial != null)
                trailMaterials.Add(t.TrailMaterial);
        }
        foreach (var text in sabersObject.GetComponentsInChildren<Text>(true))
        {
            if (text != null && text.text != null && text.text.Contains("\"trailColor\":"))
            {
                var mr = text.GetComponent<MeshRenderer>();
                if (mr != null && mr.sharedMaterial != null)
                    trailMaterials.Add(mr.sharedMaterial);
            }
        }

        var allMaterials = new List<Material>(meshMaterials);
        foreach (var tm in trailMaterials)
        {
            if (!allMaterials.Contains(tm))
                allMaterials.Add(tm);
        }

        // Snapshot original shader names, colorable status, and queues BEFORE AssetBundleLoadingTools modifies anything!
        var snapshots = new Dictionary<Material, OriginalMaterialSnapshot>();
        foreach (var m in allMaterials)
        {
            if (m == null) continue;
            snapshots[m] = new OriginalMaterialSnapshot
            {
                ShaderName = m.shader != null ? m.shader.name : string.Empty,
                Colorable = WasOriginallyColorable(m),
                RenderQueue = m.renderQueue,
                HasBigTexPreview = m.HasProperty("_BigTexturePreview"),
                HasDisplaceTex = m.HasProperty("_DisplaceTex") && m.HasProperty("_AlphaTex"),
                HasMainTextureProp = m.HasProperty("_MainTexture") && m.HasProperty("_TextureMovement"),
                HasScreenspaceProp = m.HasProperty("_Screenspace") && m.HasProperty("_Distortion"),
            };
        }

        var info = await ShaderRepair.FixShadersOnMaterialsAsync(allMaterials);

        if (GraphicsSettings.currentRenderPipeline != null)
        {
            EnsureUrpShadersLoaded();
            var missingSet = new HashSet<string>(info.MissingShaderNames ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            Shader? urpAlyngsTrail = GetUrpShader("SabersCore/URP/AlyngsFireTrailV2");
            Shader? urpFireTrail = GetUrpShader("SabersCore/URP/FireTrailV2");
            Shader? urpFresnel = GetUrpShader("SabersCore/URP/FresnelAdvanced");
            Shader? urpN5kk7 = GetUrpShader("SabersCore/URP/N5KK7Unlit");
            Shader? urpScreenspace = GetUrpShader("SabersCore/URP/ScreenspaceDistortion");
            Shader? urpOpaque = GetUrpShader("SabersCore/URP/SaberGlowOpaque");
            Shader? urpTrans = GetUrpShader("SabersCore/URP/SaberGlowTransparent");

            int fixedTrails = 0;
            int fixedMeshes = 0;
            int colorableCount = 0;

            // 1. Repair trail materials
            foreach (var tm in trailMaterials)
            {
                if (tm == null) continue;
                snapshots.TryGetValue(tm, out var snap);
                string origSn = snap.ShaderName ?? (tm.shader != null ? tm.shader.name : string.Empty);
                string curSn = tm.shader != null ? tm.shader.name : string.Empty;

                if (urpAlyngsTrail != null && (origSn.IndexOf("Alyng", StringComparison.OrdinalIgnoreCase) >= 0 || snap.HasBigTexPreview))
                {
                    tm.shader = urpAlyngsTrail;
                    tm.enableInstancing = false;
                    tm.renderQueue = snap.RenderQueue >= 3000 ? snap.RenderQueue : 4000;
                    Plugin.Log.Info($"Trail URP upgrade on '{sabersObject.name}': '{origSn}' -> '{urpAlyngsTrail.name}' (rq={tm.renderQueue})");
                    fixedTrails++;
                    continue;
                }

                if (urpFireTrail != null && (origSn.IndexOf("Fire Trail", StringComparison.OrdinalIgnoreCase) >= 0 || snap.HasDisplaceTex))
                {
                    tm.shader = urpFireTrail;
                    tm.enableInstancing = false;
                    tm.renderQueue = snap.RenderQueue >= 3000 ? snap.RenderQueue : 3000;
                    Plugin.Log.Info($"Trail URP upgrade on '{sabersObject.name}': '{origSn}' -> '{urpFireTrail.name}' (rq={tm.renderQueue})");
                    fixedTrails++;
                    continue;
                }

                if (!NeedsUrpFallback(tm, curSn, missingSet, isTrail: true))
                    continue;

                // Generic trail fallback: clone native Beat Saber 1.47 DefaultTrailMaterial properties/keywords
                Texture? customMainTex = null;
                Vector2 scale = Vector2.one;
                Vector2 offset = Vector2.zero;
                try
                {
                    foreach (var prop in tm.GetTexturePropertyNames())
                    {
                        var t = tm.GetTexture(prop);
                        if (t == null) continue;
                        if (prop == "_MainTex" || customMainTex == null)
                        {
                            customMainTex = t;
                            scale = tm.GetTextureScale(prop);
                            offset = tm.GetTextureOffset(prop);
                            if (prop == "_MainTex") break;
                        }
                    }
                }
                catch { }

                Color col = tm.HasProperty(MaterialProperties.Color)
                    ? tm.GetColor(MaterialProperties.Color)
                    : (tm.HasProperty("_TintColor") ? tm.GetColor("_TintColor") : Color.white);

                if (nativeTrailMaterial != null && nativeTrailShader != null)
                {
                    tm.shader = nativeTrailShader;
                    tm.CopyPropertiesFromMaterial(nativeTrailMaterial);
                    tm.shaderKeywords = nativeTrailMaterial.shaderKeywords;
                    tm.renderQueue = nativeTrailMaterial.renderQueue;
                    if (customMainTex != null && tm.HasProperty("_MainTex"))
                    {
                        tm.SetTexture("_MainTex", customMainTex);
                        tm.SetTextureScale("_MainTex", scale);
                        tm.SetTextureOffset("_MainTex", offset);
                    }
                }
                else if (urpTrans != null)
                {
                    tm.shader = urpTrans;
                    if (customMainTex != null && tm.HasProperty("_MainTex"))
                    {
                        tm.SetTexture("_MainTex", customMainTex);
                        tm.SetTextureScale("_MainTex", scale);
                        tm.SetTextureOffset("_MainTex", offset);
                    }
                }

                if (tm.HasProperty(MaterialProperties.Color)) tm.SetColor(MaterialProperties.Color, col);
                if (tm.HasProperty(MaterialProperties.BaseColor)) tm.SetColor(MaterialProperties.BaseColor, col);
                Plugin.Log.Info($"Trail URP fallback on '{sabersObject.name}': orig='{origSn}' -> '{tm.shader?.name}'");
                fixedTrails++;
            }

            // 2. Repair saber mesh materials with exact URP equivalents that PRESERVE _CustomColors & dynamic map coloring!
            foreach (var m in meshMaterials)
            {
                if (m == null || trailMaterials.Contains(m)) continue;
                snapshots.TryGetValue(m, out var snap);
                string origSn = snap.ShaderName ?? (m.shader != null ? m.shader.name : string.Empty);
                string curSn = m.shader != null ? m.shader.name : string.Empty;
                bool isColorable = snap.Colorable;

                // Exact shader matches preserve EVERY texture/speed/intensity property automatically!
                Shader? exactTarget = null;
                if (urpAlyngsTrail != null && (origSn.IndexOf("Alyng", StringComparison.OrdinalIgnoreCase) >= 0 || snap.HasBigTexPreview))
                    exactTarget = urpAlyngsTrail;
                else if (urpFireTrail != null && (origSn.IndexOf("Fire Trail", StringComparison.OrdinalIgnoreCase) >= 0 || snap.HasDisplaceTex))
                    exactTarget = urpFireTrail;
                else if (urpFresnel != null && origSn.IndexOf("FresnelAdvanced", StringComparison.OrdinalIgnoreCase) >= 0)
                    exactTarget = urpFresnel;
                else if (urpN5kk7 != null && (origSn.IndexOf("N5KK7", StringComparison.OrdinalIgnoreCase) >= 0 || snap.HasMainTextureProp))
                    exactTarget = urpN5kk7;
                else if (urpScreenspace != null && (origSn.IndexOf("ScreenspaceDistortion", StringComparison.OrdinalIgnoreCase) >= 0 || snap.HasScreenspaceProp))
                    exactTarget = urpScreenspace;

                if (exactTarget != null)
                {
                    m.shader = exactTarget;
                    m.enableInstancing = false;
                    if (snap.RenderQueue > 0) m.renderQueue = snap.RenderQueue;
                    if (m.HasProperty(MaterialProperties.CustomColors))
                        m.SetFloat(MaterialProperties.CustomColors, isColorable ? 1f : 0f);
                    if (isColorable) colorableCount++;
                    fixedMeshes++;
                    continue;
                }

                if (!NeedsUrpFallback(m, curSn, missingSet, isTrail: false))
                {
                    if (isColorable) colorableCount++;
                    continue;
                }

                Texture? tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Vector2 scale = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one;
                Vector2 offset = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;
                Color col = m.HasProperty(MaterialProperties.Color) ? m.GetColor(MaterialProperties.Color) : Color.white;
                float glow = m.HasProperty(MaterialProperties.Glow) ? m.GetFloat(MaterialProperties.Glow) : 1f;
                bool isTransparent = snap.RenderQueue >= 3000
                    || origSn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0
                    || origSn.IndexOf("Additive", StringComparison.OrdinalIgnoreCase) >= 0
                    || origSn.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) >= 0
                    || origSn.IndexOf("Fade", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isCutout = !isTransparent && ((snap.RenderQueue >= 2400 && snap.RenderQueue < 2700)
                    || origSn.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0);
                float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;

                Shader? target = isTransparent
                    ? (urpTrans ?? Shader.Find("Sprites/Default"))
                    : (urpOpaque ?? Shader.Find("Unlit/Color"));

                if (target == null) continue;

                m.shader = target;
                m.enableInstancing = false;
                if (snap.RenderQueue > 0) m.renderQueue = snap.RenderQueue;

                if (tex != null && m.HasProperty("_MainTex"))
                {
                    m.SetTexture("_MainTex", tex);
                    m.SetTextureScale("_MainTex", scale);
                    m.SetTextureOffset("_MainTex", offset);
                }
                if (m.HasProperty(MaterialProperties.Color)) m.SetColor(MaterialProperties.Color, col);
                if (m.HasProperty(MaterialProperties.BaseColor)) m.SetColor(MaterialProperties.BaseColor, col);
                if (m.HasProperty(MaterialProperties.CustomColors)) m.SetFloat(MaterialProperties.CustomColors, isColorable ? 1f : 0f);
                if (m.HasProperty(MaterialProperties.Glow)) m.SetFloat(MaterialProperties.Glow, glow);
                if (m.HasProperty(MaterialProperties.Bloom)) m.SetFloat(MaterialProperties.Bloom, isColorable ? 1f : 0f);
                if (isTransparent && m.HasProperty("_UseVertexColor"))
                    m.SetFloat("_UseVertexColor", origSn.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) >= 0 ? 1f : 0f);
                if (isCutout && m.HasProperty("_AlphaCutout"))
                {
                    m.SetFloat("_AlphaCutout", 1f);
                    if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
                }

                if (isColorable) colorableCount++;
                fixedMeshes++;
            }

            if (fixedMeshes > 0 || fixedTrails > 0)
            {
                string miss = missingSet.Count > 0 ? string.Join(", ", missingSet.Take(8)) : "none";
                Plugin.Log.Info($"URP shader repair on '{sabersObject.name}': meshes={fixedMeshes}, trails={fixedTrails}, colorable={colorableCount}, missing=[{miss}]");
            }
        }

        return info;
    }

    private static bool WasOriginallyColorable(Material m)
    {
        if (!m.HasProperty(MaterialProperties.Color)) return false;
        if (m.HasProperty(MaterialProperties.CustomColors))
            return m.GetFloat(MaterialProperties.CustomColors) > 0f;
        if (m.HasProperty(MaterialProperties.Glow) && m.GetFloat(MaterialProperties.Glow) > 0f)
            return true;
        if (m.HasProperty(MaterialProperties.Bloom) && m.GetFloat(MaterialProperties.Bloom) > 0f)
            return true;
        return false;
    }

    private static bool NeedsUrpFallback(Material m, string sn, HashSet<string> missingSet, bool isTrail)
    {
        if (m.shader == null || !m.shader.isSupported || sn == "Hidden/InternalErrorShader")
            return true;
        if (sn.StartsWith("SabersCore/URP/", StringComparison.OrdinalIgnoreCase))
            return false;
        if (missingSet.Contains(sn))
            return true;
        if (sn.Equals("Universal Render Pipeline/Lit", StringComparison.OrdinalIgnoreCase)
            || sn.Equals("Universal Render Pipeline/Simple Lit", StringComparison.OrdinalIgnoreCase))
            return true;

        if (isTrail)
        {
            if (nativeTrailShader != null && m.shader == nativeTrailShader)
                return false;
            return true;
        }

        if (sn.StartsWith("Universal Render Pipeline/", StringComparison.OrdinalIgnoreCase)
            || sn.StartsWith("Shader Graphs/", StringComparison.OrdinalIgnoreCase)
            || sn.StartsWith("Unlit/", StringComparison.OrdinalIgnoreCase)
            || sn.Equals("Sprites/Default", StringComparison.OrdinalIgnoreCase)
            || (nativeBladeShader != null && m.shader == nativeBladeShader))
            return false;

        if (sn.StartsWith("Custom/", StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }
}
