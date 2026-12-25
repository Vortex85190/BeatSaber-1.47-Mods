using System;
using System.Collections.Generic;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;

namespace VRC2BeatSaber.Physics
{
    /// <summary>
    /// High-performance, GC-free runtime VRChat PhysBones simulator for Beat Saber.
    /// Runs after IK in LateUpdate so ears, tail, fur tufts, cheeks, wings, and clothing
    /// react smoothly to 72/90/120/144Hz VR movement with VRC pull/spring/stiffness/immobile/gravity/limits/colliders.
    /// </summary>
    public class VrcPhysBoneSimulator : MonoBehaviour
    {
        private class RuntimeCollider
        {
            public Transform root;
            public int shapeType; // 0=Sphere, 1=Capsule, 2=Plane
            public float radius;
            public float height;
            public Vector3 localPos;
            public Quaternion localRot;
            public bool insideBounds;

            // Cached per-frame world data
            public Vector3 worldCenter;
            public Vector3 worldAxis;
            public float worldRadius;
            public float worldHalfSegment;
        }

        private class BoneNode
        {
            public Transform transform;
            public Transform parent;
            public int depth;
            public Quaternion restLocalRot;
            public Vector3 restLocalPos;
            public Vector3 restBoneDirLocal; // Direction from this bone to its child (or endpoint) in local space
            public Quaternion limitFrameLocal; // Precomputed limit frame (local +Y aligned with restBoneDirLocal * limitRotation)
            public Vector3 localYawAxis;     // Avatar Up axis expressed in bone local space
            public Vector3 localPitchAxis;   // Avatar Right axis expressed in bone local space
            public Vector3 localRollAxis;    // Avatar Forward axis expressed in bone local space
            public float boneLength;

            // Pre-evaluated per-node VRChat curve parameters (0-GC & fast in StepSimulation)
            public float effPullRate; // Precomputed -ln(1 - pullBase) * 60 -> avoids Mathf.Pow per bone per frame!
            public float effSpring;
            public float effGravity;
            public float effGravityFalloff;
            public float effImmobile;
            public float effRadius;
            public float effMaxAngleX;
            public float effMaxAngleZ;

            public Vector3 curTipWorld;
            public Vector3 prevTipWorld;
            public Vector3 prevParentPos;
            public bool initialized;
        }

        private class RuntimeChain
        {
            public VrcBsPhysBoneData config;
            public bool isTail;
            public int wingSide; // 0 = not a wing, -1 = Left wing, +1 = Right wing
            public int maxDepth;
            public List<BoneNode> nodes = new List<BoneNode>();
            public List<RuntimeCollider> colliders = new List<RuntimeCollider>();
        }

        private readonly List<RuntimeCollider> _allColliders = new List<RuntimeCollider>();
        private readonly List<RuntimeChain> _chains = new List<RuntimeChain>();
        private bool _isBuilt;
        private float _wagPhase;
        private float _wingPhase;
        private float _stepAccum;
        private float _minStepInterval; // 0 = native VR Hz (Haute/Ultra), 1/60 (Moyenne), 1/45 (Basse)

        public void SetQualityPreset(string qualityPreset)
        {
            string q = (qualityPreset ?? "Haute").Trim();
            if (q.Equals("Basse", StringComparison.OrdinalIgnoreCase))
                _minStepInterval = 1f / 45f;
            else if (q.Equals("Moyenne", StringComparison.OrdinalIgnoreCase))
                _minStepInterval = 1f / 60f;
            else
                _minStepInterval = 0f; // Native 72/90/120/144 Hz
        }

        public int ActiveChainCount => _chains.Count;
        public int ActiveBoneCount { get; private set; }
        public bool HasTailChain { get; private set; }
        public bool HasWingChains { get; private set; }

        public void Initialize(VrcBsAvatarManifest manifest)
        {
            _allColliders.Clear();
            _chains.Clear();
            ActiveBoneCount = 0;
            HasTailChain = false;
            HasWingChains = false;
            _isBuilt = false;

            // 1. Resolve all colliders
            if (manifest != null && manifest.colliders != null)
            {
                foreach (var c in manifest.colliders)
                {
                    Transform rt = string.IsNullOrEmpty(c.rootTransformPath)
                        ? transform
                        : transform.Find(c.rootTransformPath);
                    if (rt == null) rt = transform;

                    _allColliders.Add(new RuntimeCollider
                    {
                        root = rt,
                        shapeType = c.shapeType,
                        radius = Mathf.Max(0.001f, c.radius),
                        height = Mathf.Max(0f, c.height),
                        localPos = c.position.ToVector3(),
                        localRot = Quaternion.Euler(c.rotationEuler.ToVector3()),
                        insideBounds = c.insideBounds
                    });
                }
            }

            // Collect all PhysBone roots to honor ignoreOtherPhysBones
            var allPhysBoneRoots = new HashSet<Transform>();
            var physList = manifest?.physBones != null
                ? new List<VrcBsPhysBoneData>(manifest.physBones)
                : new List<VrcBsPhysBoneData>();

            foreach (var pb in physList)
            {
                if (string.IsNullOrEmpty(pb.rootTransformPath)) continue;
                Transform rt = transform.Find(pb.rootTransformPath);
                if (rt != null) allPhysBoneRoots.Add(rt);
            }

            // 2. Build chains from manifest
            var coveredTransforms = new HashSet<Transform>();
            foreach (var pb in physList)
            {
                if (string.IsNullOrEmpty(pb.rootTransformPath)) continue;
                Transform rootTr = transform.Find(pb.rootTransformPath);
                if (rootTr == null) continue;

                var ignoreSet = new HashSet<Transform>();
                if (pb.ignoreTransformPaths != null)
                {
                    foreach (var p in pb.ignoreTransformPaths)
                    {
                        if (string.IsNullOrEmpty(p)) continue;
                        Transform ig = transform.Find(p);
                        if (ig != null) ignoreSet.Add(ig);
                    }
                }

                bool isTail = IsTailName(pb.name) || IsTailName(pb.rootTransformPath) || IsTailName(rootTr.name);
                bool isWing = !isTail && (IsWingBoneName(pb.name) || IsWingBoneName(pb.rootTransformPath) || IsWingBoneName(rootTr.name));
                int wingSide = isWing ? DetermineWingSide(rootTr, pb.name + " " + rootTr.name) : 0;
                var chain = new RuntimeChain { config = pb, isTail = isTail, wingSide = wingSide };

                if (pb.colliderIndices != null)
                {
                    foreach (int idx in pb.colliderIndices)
                    {
                        if (idx >= 0 && idx < _allColliders.Count)
                            chain.colliders.Add(_allColliders[idx]);
                    }
                }

                BuildChainRecursive(rootTr, rootTr, pb, ignoreSet, allPhysBoneRoots, 0, chain.nodes);

                if (chain.nodes.Count > 0)
                {
                    FinalizeChainCurvesAndLimits(chain);
                    _chains.Add(chain);
                    ActiveBoneCount += chain.nodes.Count;
                    if (isTail) HasTailChain = true;
                    if (wingSide != 0) HasWingChains = true;
                    foreach (var n in chain.nodes) coveredTransforms.Add(n.transform);
                }
            }

            // 3. Universal Runtime VRChat Physics Fallback:
            //    Auto-discovers uncovered Wings, Tail, Ears, CheekFluff, and Clothing Straps/Belts
            //    so any VRChat avatar (humanoid, anime, furry, dragon, angel/demon) works cleanly out of the box!
            DiscoverFallbackUniversalChains(coveredTransforms, allPhysBoneRoots);

            _isBuilt = _chains.Count > 0;
        }

        private void DiscoverFallbackUniversalChains(HashSet<Transform> covered, HashSet<Transform> allPhysBoneRoots)
        {
            var candidates = new List<(Transform root, bool isTail, int wingSide, VrcBsPhysBoneData cfg)>();

            // Scan skeleton for uncovered Wings, Tail, Ear, CheekFluff, and Belt/Strap root chains
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (tr == transform) continue;
                if (covered.Contains(tr) || allPhysBoneRoots.Contains(tr)) continue;
                // Skip secondary/clothing armatures (only simulate main body skeleton bones)
                if (IsInsideSecondaryArmature(tr)) continue;

                string lower = tr.name.ToLowerInvariant();
                string parentLower = tr.parent != null ? tr.parent.name.ToLowerInvariant() : "";

                if (IsWingBoneName(lower) && !IsWingBoneName(parentLower))
                {
                    // Works for single-bone rigid wings (endpointPosition) AND multi-segment / feathered wings (multiChildType = 2 Average)!
                    int side = DetermineWingSide(tr, tr.name);
                    candidates.Add((tr, false, side, new VrcBsPhysBoneData
                    {
                        name = tr.name,
                        source = "AutoWing",
                        pull = 0.28f,
                        spring = 0.55f,
                        stiffness = 0.35f,
                        gravity = 0.03f,
                        gravityFalloff = 0.4f,
                        immobile = 0.40f,
                        limitType = 1,
                        maxAngleX = 55f,
                        radius = 0.04f,
                        multiChildType = 2,
                        endpointPosition = new Vec3Data(side * 0.25f, 0.05f, -0.08f)
                    }));
                    continue;
                }

                if (tr.childCount == 0) continue;

                if (!HasTailChain && IsTailName(lower) && !IsTailName(parentLower))
                {
                    candidates.Add((tr, true, 0, new VrcBsPhysBoneData
                    {
                        name = tr.name,
                        source = "AutoTail",
                        pull = 0.18f,
                        spring = 0.65f,
                        stiffness = 0.22f,
                        gravity = 0.04f,
                        gravityFalloff = 0.3f,
                        immobile = 0.30f,
                        limitType = 1,
                        maxAngleX = 60f,
                        radius = 0.04f,
                        endpointPosition = new Vec3Data(0f, 0.08f, 0f)
                    }));
                }
                else if (lower.Contains("ear") && !lower.Contains("ring") && !lower.Contains("wear") && !parentLower.Contains("ear"))
                {
                    candidates.Add((tr, false, 0, new VrcBsPhysBoneData
                    {
                        name = tr.name,
                        source = "AutoEar",
                        pull = 0.22f,
                        spring = 0.72f,
                        stiffness = 0.25f,
                        gravity = 0.02f,
                        immobile = 0.45f,
                        limitType = 1,
                        maxAngleX = 35f,
                        radius = 0.03f,
                        endpointPosition = new Vec3Data(0f, 0.06f, 0f)
                    }));
                }
                else if ((lower.Contains("cheekfluff") || lower.Contains("fluff")) && !parentLower.Contains("fluff"))
                {
                    candidates.Add((tr, false, 0, new VrcBsPhysBoneData
                    {
                        name = tr.name,
                        source = "AutoFluff",
                        pull = 0.24f,
                        spring = 0.68f,
                        stiffness = 0.20f,
                        gravity = 0.02f,
                        immobile = 0.55f,
                        limitType = 1,
                        maxAngleX = 28f,
                        radius = 0.025f,
                        endpointPosition = new Vec3Data(0f, 0.05f, 0f)
                    }));
                }
                else if (IsClothingBeltOrStrapName(lower) && !IsClothingBeltOrStrapName(parentLower))
                {
                    candidates.Add((tr, false, 0, new VrcBsPhysBoneData
                    {
                        name = tr.name,
                        source = "AutoBelt",
                        pull = 0.22f,
                        spring = 0.60f,
                        stiffness = 0.22f,
                        gravity = 0.14f,
                        gravityFalloff = 0.35f,
                        immobile = 0.35f,
                        limitType = 1,
                        maxAngleX = 48f,
                        radius = 0.025f,
                        endpointPosition = new Vec3Data(0f, 0.055f, 0f)
                    }));
                }
            }

            foreach (var (root, isTail, wingSide, cfg) in candidates)
            {
                if (isTail && HasTailChain) continue;
                if (covered.Contains(root)) continue;

                var chain = new RuntimeChain { config = cfg, isTail = isTail, wingSide = wingSide };
                BuildChainRecursive(root, root, cfg, new HashSet<Transform>(), allPhysBoneRoots, 0, chain.nodes);
                if (chain.nodes.Count > 0)
                {
                    FinalizeChainCurvesAndLimits(chain);
                    _chains.Add(chain);
                    ActiveBoneCount += chain.nodes.Count;
                    if (isTail) HasTailChain = true;
                    if (wingSide != 0) HasWingChains = true;
                    foreach (var n in chain.nodes) covered.Add(n.transform);
                }
            }
        }

        private bool IsInsideSecondaryArmature(Transform tr)
        {
            Transform cur = tr.parent;
            while (cur != null && cur != transform)
            {
                string l = cur.name.ToLowerInvariant();
                if (l.Contains("ultra") || (l.Contains("armature") && cur.parent != transform))
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool IsTailName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string l = name.ToLowerInvariant();
            return l.Contains("tail") || l.Contains("queue");
        }

        public static bool IsWingBoneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string l = name.ToLowerInvariant();
            if (l.Contains("swing") || l.Contains("drawing") || l.Contains("sewing")
                || l.Contains("glowing") || l.Contains("following") || l.Contains("flowing"))
                return false;
            return l.Contains("wing") || l.Contains("aile") || l.Contains("tsubasa")
                || l.Contains("pinion") || l.Contains("hane");
        }

        private int DetermineWingSide(Transform tr, string hint)
        {
            string l = (hint ?? "").ToLowerInvariant();
            if (l.Contains("left") || l.EndsWith(".l") || l.EndsWith("_l") || l.Contains(".l ") || l.Contains("_l_") || l.StartsWith("l_"))
                return -1;
            if (l.Contains("right") || l.EndsWith(".r") || l.EndsWith("_r") || l.Contains(".r ") || l.Contains("_r_") || l.StartsWith("r_"))
                return 1;
            if (tr != null)
            {
                Vector3 localPos = transform.InverseTransformPoint(tr.position);
                if (localPos.x < -0.005f) return -1;
                if (localPos.x > 0.005f) return 1;
            }
            return 1;
        }

        public static float EvaluateWingFlapAngle(float phase, int depth, int maxDepth, float amplitude)
        {
            if (amplitude <= 0.001f) return 0f;
            float segT = maxDepth > 0 ? Mathf.Clamp01((float)depth / maxDepth) : 0f;
            float delayedPhase = phase - depth * 0.65f;
            float weight = Mathf.Lerp(0.80f, 1.25f, segT) / Mathf.Max(1f, (maxDepth + 1) * 0.45f);
            return Mathf.Sin(delayedPhase) * amplitude * weight;
        }

        private static bool IsClothingBeltOrStrapName(string lower)
        {
            if (string.IsNullOrEmpty(lower)) return false;
            if (lower == "belt" || lower == "front_belt" || lower.Contains("physic")) return false;
            return lower.Contains("sidebelt")
                || lower.Contains("beltjig")
                || lower.Contains("forntbelt")
                || lower.Contains("frontbelt")
                || lower.Contains("flagjig")
                || lower.Contains("strap")
                || lower.Contains("ribbon")
                || lower.Contains("harness");
        }

        private void BuildChainRecursive(
            Transform current,
            Transform chainRoot,
            VrcBsPhysBoneData pb,
            HashSet<Transform> ignoreSet,
            HashSet<Transform> allPhysBoneRoots,
            int depth,
            List<BoneNode> outNodes)
        {
            if (current == null || ignoreSet.Contains(current)) return;
            if (current != chainRoot && pb.ignoreOtherPhysBones && allPhysBoneRoots.Contains(current))
                return;

            // Gather valid children
            var validChildren = new List<Transform>();
            for (int i = 0; i < current.childCount; i++)
            {
                Transform ch = current.GetChild(i);
                if (ignoreSet.Contains(ch)) continue;
                if (pb.ignoreOtherPhysBones && allPhysBoneRoots.Contains(ch)) continue;
                validChildren.Add(ch);
            }

            Vector3 localDir = Vector3.up;
            float len = 0.05f;
            bool createNode = false;

            if (validChildren.Count == 1)
            {
                Vector3 lp = validChildren[0].localPosition;
                len = lp.magnitude;
                if (len > 0.0005f)
                {
                    localDir = lp / len;
                    createNode = true;
                }
            }
            else if (validChildren.Count > 1)
            {
                if (pb.multiChildType == 1) // First
                {
                    Vector3 lp = validChildren[0].localPosition;
                    len = lp.magnitude;
                    if (len > 0.0005f)
                    {
                        localDir = lp / len;
                        createNode = true;
                    }
                }
                else if (pb.multiChildType == 2) // Average
                {
                    Vector3 avg = Vector3.zero;
                    foreach (var ch in validChildren) avg += ch.localPosition;
                    avg /= validChildren.Count;
                    len = avg.magnitude;
                    if (len > 0.0005f)
                    {
                        localDir = avg / len;
                        createNode = true;
                    }
                }
                // multiChildType == 0 (Ignore): branch root stays fixed, children become sub-chains
            }
            else
            {
                // Leaf bone: simulate if endpointPosition is set
                Vector3 ep = pb.endpointPosition.ToVector3();
                len = ep.magnitude;
                if (len > 0.0005f)
                {
                    localDir = ep / len;
                    createNode = true;
                }
            }

            if (createNode)
            {
                Vector3 yawLocal = current.InverseTransformDirection(transform.up);
                Vector3 pitchLocal = current.InverseTransformDirection(transform.right);
                Vector3 rollLocal = current.InverseTransformDirection(transform.forward);
                var node = new BoneNode
                {
                    transform = current,
                    parent = current.parent,
                    depth = depth,
                    restLocalRot = current.localRotation,
                    restLocalPos = current.localPosition,
                    restBoneDirLocal = localDir,
                    localYawAxis = yawLocal.sqrMagnitude > 0.0001f ? yawLocal.normalized : Vector3.up,
                    localPitchAxis = pitchLocal.sqrMagnitude > 0.0001f ? pitchLocal.normalized : Vector3.right,
                    localRollAxis = rollLocal.sqrMagnitude > 0.0001f ? rollLocal.normalized : Vector3.forward,
                    boneLength = len,
                    initialized = false
                };
                outNodes.Add(node);
            }

            foreach (var ch in validChildren)
            {
                BuildChainRecursive(ch, chainRoot, pb, ignoreSet, allPhysBoneRoots, depth + 1, outNodes);
            }
        }

        /// <summary>
        /// Pre-evaluates VRChat AnimationCurve multipliers and limit rotation frames once per chain
        /// at load time so LateUpdate StepSimulation stays strictly 0-GC at 72/90/120/144 Hz VR.
        /// </summary>
        private static void FinalizeChainCurvesAndLimits(RuntimeChain chain)
        {
            var pb = chain.config;
            var nodes = chain.nodes;
            int maxDepth = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].depth > maxDepth) maxDepth = nodes[i].depth;
            }
            chain.maxDepth = maxDepth;

            Quaternion limitRotOffset = Quaternion.Euler(pb.limitRotation.ToVector3());
            bool isAdvanced = pb.integrationType == 1;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                float t = maxDepth > 0 ? Mathf.Clamp01((float)n.depth / maxDepth) : 0f;

                float pull = Mathf.Clamp01(pb.pull * EvaluateCurve(pb.pullCurve, t));
                float stiffness = Mathf.Clamp01(pb.stiffness * EvaluateCurve(pb.stiffnessCurve, t));
                float pullBase = isAdvanced
                    ? Mathf.Clamp(pull * 0.50f + stiffness * 0.35f, 0.02f, 0.95f)
                    : Mathf.Clamp(pull * 0.45f + stiffness * 0.25f, 0.02f, 0.92f);
                n.effPullRate = -Mathf.Log(1f - pullBase) * 60f;

                n.effSpring = Mathf.Clamp01(pb.spring * EvaluateCurve(pb.springCurve, t));
                n.effGravity = pb.gravity * EvaluateCurve(pb.gravityCurve, t);
                n.effGravityFalloff = Mathf.Clamp01(pb.gravityFalloff * EvaluateCurve(pb.gravityFalloffCurve, t));
                n.effImmobile = Mathf.Clamp01(pb.immobile * EvaluateCurve(pb.immobileCurve, t));
                n.effRadius = Mathf.Max(0.001f, pb.radius * EvaluateCurve(pb.radiusCurve, t));
                n.effMaxAngleX = Mathf.Clamp(pb.maxAngleX * EvaluateCurve(pb.maxAngleXCurve, t), 0f, 175f);
                n.effMaxAngleZ = Mathf.Clamp(pb.maxAngleZ * EvaluateCurve(pb.maxAngleZCurve, t), 0f, 175f);

                Quaternion alignToRest = Quaternion.FromToRotation(Vector3.up, n.restBoneDirLocal);
                n.limitFrameLocal = alignToRest * limitRotOffset;
            }
        }

        private static float EvaluateCurve(List<VrcBsCurveKey> keys, float t)
        {
            if (keys == null || keys.Count == 0) return 1f;
            if (keys.Count == 1) return keys[0].value;
            if (t <= keys[0].time) return keys[0].value;
            int last = keys.Count - 1;
            if (t >= keys[last].time) return keys[last].value;

            for (int i = 0; i < last; i++)
            {
                var k0 = keys[i];
                var k1 = keys[i + 1];
                if (t >= k0.time && t <= k1.time)
                {
                    float span = k1.time - k0.time;
                    if (span <= 0.00001f) return k1.value;
                    return Mathf.Lerp(k0.value, k1.value, (t - k0.time) / span);
                }
            }
            return keys[last].value;
        }

        public void ResetPose()
        {
            for (int c = 0; c < _chains.Count; c++)
            {
                var nodes = _chains[c].nodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    if (n.transform == null) continue;
                    n.transform.localRotation = n.restLocalRot;
                    n.initialized = false;
                }
            }
        }

        /// <summary>
        /// Steps PhysBones after AvatarIKController has updated the base skeleton.
        /// Called explicitly by AvatarIKController in LateUpdate to guarantee strict IK -> PhysBones ordering.
        /// floorY enables smooth ground collision so the furry tail brushes/slides over the Beat Saber floor.
        /// </summary>
        public void StepSimulation(float deltaTime, float floorY = 0f)
        {
            if (!_isBuilt) return;

            if (_minStepInterval > 0f)
            {
                _stepAccum += deltaTime;
                if (_stepAccum < _minStepInterval) return;
                deltaTime = _stepAccum;
                _stepAccum = 0f;
            }

            var cfg = PluginConfig.Instance;
            float dt = Mathf.Clamp(deltaTime, 0.001f, 0.04f);

            // Advance repeating tail wag & wing flap oscillators cleanly
            float wagSpeed = cfg != null ? Mathf.Clamp(cfg.TailWagSpeed, 0.1f, 5.0f) : 1.2f;
            _wagPhase += dt * wagSpeed * Mathf.PI * 2f;
            if (_wagPhase > Mathf.PI * 200f) _wagPhase -= Mathf.PI * 200f;

            float wingSpeed = cfg != null ? Mathf.Clamp(cfg.WingFlapSpeed, 0.1f, 3.5f) : 0.45f;
            _wingPhase += dt * wingSpeed * Mathf.PI * 2f;
            if (_wingPhase > Mathf.PI * 200f) _wingPhase -= Mathf.PI * 200f;

            bool physEnabled = cfg == null || cfg.EnablePhysBones;
            float intensity = cfg != null ? Mathf.Clamp(cfg.PhysBoneIntensity, 0f, 2f) : 1f;
            float gravityScale = cfg != null ? Mathf.Clamp(cfg.PhysBoneGravityScale, 0f, 2.5f) : 1f;
            bool useColliders = cfg == null || cfg.EnableColliders;
            bool tailFeatureEnabled = cfg == null || cfg.AvatarHasTail;
            bool wingFeatureEnabled = cfg == null || cfg.AvatarHasWings;
            bool useFloorCollider = tailFeatureEnabled && (cfg == null || cfg.EnableTailFloorCollider);

            bool wagEnabled = tailFeatureEnabled && cfg != null && cfg.EnableTailWag;
            float tailPitch = tailFeatureEnabled && cfg != null ? Mathf.Clamp(cfg.TailPitchOffset, -65f, 65f) : 0f;
            float tailYaw = tailFeatureEnabled && cfg != null ? Mathf.Clamp(cfg.TailYawOffset, -65f, 65f) : 0f;
            float wagAmp = cfg != null ? Mathf.Clamp(cfg.TailWagAmplitude, 0f, 45f) : 16f;
            float wagVert = cfg != null ? Mathf.Clamp(cfg.TailWagVertical, 0f, 25f) : 4f;

            bool wingFlapEnabled = wingFeatureEnabled && (cfg == null || cfg.EnableWingFlap);
            float wingFold = wingFeatureEnabled && cfg != null ? Mathf.Clamp(cfg.WingFoldOffset, -60f, 60f) : 0f;
            float wingPitch = wingFeatureEnabled && cfg != null ? Mathf.Clamp(cfg.WingPitchOffset, -45f, 45f) : 0f;
            float wingAmp = cfg != null ? Mathf.Clamp(cfg.WingFlapAmplitude, 0f, 45f) : 14f;

            bool runVerlet = physEnabled && intensity > 0.001f;
            float clampedIntensity = Mathf.Clamp01(intensity);
            bool fullIntensity = clampedIntensity >= 0.999f;

            // Update world collider transforms once per frame
            if (runVerlet && useColliders && _allColliders.Count > 0)
            {
                for (int i = 0; i < _allColliders.Count; i++)
                {
                    var col = _allColliders[i];
                    if (col.root == null) continue;
                    float lossyScale = Mathf.Max(0.001f, col.root.lossyScale.y);
                    col.worldCenter = col.root.TransformPoint(col.localPos);
                    col.worldAxis = (col.root.rotation * col.localRot * Vector3.up).normalized;
                    col.worldRadius = col.radius * lossyScale;
                    col.worldHalfSegment = Mathf.Max(0f, (col.height * 0.5f - col.radius) * lossyScale);
                }
            }

            // Simulate each PhysBone chain (with Tail Position & Auto-Wag layered cleanly underneath Verlet physics!)
            for (int c = 0; c < _chains.Count; c++)
            {
                var chain = _chains[c];
                var pb = chain.config;
                var nodes = chain.nodes;
                int nodeCount = nodes.Count;
                bool isAdvanced = pb.integrationType == 1;

                // Normalize traveling-wave amplitude across multi-segment tails (e.g. 9 segments -> smooth S-curve)
                float tailSegScale = chain.isTail ? (1f / Mathf.Max(1f, nodeCount * 0.32f)) : 1f;

                for (int i = 0; i < nodeCount; i++)
                {
                    var n = nodes[i];
                    if (n.transform == null || n.parent == null) continue;

                    // Compute target rest local rotation (including Tail Position & Repeating Auto-Wag if tail!)
                    Quaternion targetRestLocal = n.restLocalRot;
                    if (chain.isTail)
                    {
                        float pitchDeg = 0f;
                        float yawDeg = 0f;

                        // Distribute user base tail position smoothly across the first 2 root segments
                        if (i == 0)
                        {
                            pitchDeg += tailPitch * 0.70f;
                            yawDeg += tailYaw * 0.70f;
                        }
                        else if (i == 1)
                        {
                            pitchDeg += tailPitch * 0.30f;
                            yawDeg += tailYaw * 0.30f;
                        }

                        // Repeating traveling-wave furry tail wag!
                        if (wagEnabled && (wagAmp > 0.01f || wagVert > 0.01f))
                        {
                            float phase = _wagPhase - i * 0.55f;
                            float w = Mathf.Lerp(0.55f, 1.15f, nodeCount > 1 ? (float)i / (nodeCount - 1) : 1f) * tailSegScale;
                            yawDeg += Mathf.Sin(phase) * wagAmp * w;
                            pitchDeg += Mathf.Sin(phase * 2f) * wagVert * w;
                        }

                        // Negative Yaw = Gauche (-X), Positive Yaw = Droite (+X) for a backward-pointing tail
                        if (Mathf.Abs(yawDeg) > 0.001f)
                            targetRestLocal = targetRestLocal * Quaternion.AngleAxis(-yawDeg, n.localYawAxis);
                        // Negative Pitch = Bas (-Y), Positive Pitch = Haut (+Y) for a backward-pointing tail
                        if (Mathf.Abs(pitchDeg) > 0.001f)
                            targetRestLocal = targetRestLocal * Quaternion.AngleAxis(pitchDeg, n.localPitchAxis);
                    }
                    else if (chain.wingSide != 0)
                    {
                        // Symmetrical Wing Fold/Spread + Wing Height + Travelling-Wave Flapping (Dragon, Angel, Demon, Fairy, Cyber...)
                        float foldDeg = 0f;
                        float liftDeg = 0f;

                        if (n.depth == 0)
                        {
                            foldDeg += wingFold * 0.72f;
                            liftDeg += wingPitch * 0.72f;
                        }
                        else if (n.depth == 1)
                        {
                            foldDeg += wingFold * 0.28f;
                            liftDeg += wingPitch * 0.28f;
                        }

                        if (wingFlapEnabled && wingAmp > 0.01f)
                        {
                            float flap = EvaluateWingFlapAngle(_wingPhase, n.depth, chain.maxDepth, wingAmp);
                            liftDeg += flap;
                            foldDeg += flap * 0.40f;
                        }

                        // Symmetrical Left (-1) vs Right (+1) around Avatar Up (fold) & Avatar Forward (lift)
                        if (Mathf.Abs(foldDeg) > 0.001f)
                            targetRestLocal = targetRestLocal * Quaternion.AngleAxis(-chain.wingSide * foldDeg, n.localYawAxis);
                        if (Mathf.Abs(liftDeg) > 0.001f)
                            targetRestLocal = targetRestLocal * Quaternion.AngleAxis(chain.wingSide * liftDeg, n.localRollAxis);
                    }

                    // Apply animated rest rotation
                    n.transform.localRotation = targetRestLocal;

                    if (!runVerlet)
                    {
                        n.initialized = false;
                        continue;
                    }

                    // Per-node precomputed VRChat parameters (0-GC, no Mathf.Pow per bone!)
                    float spring = Mathf.Clamp01(n.effSpring * intensity);
                    float immobile = n.effImmobile;
                    float gravity = n.effGravity * gravityScale * intensity;

                    float damping = isAdvanced
                        ? Mathf.Clamp01(Mathf.Lerp(0.18f, 0.95f, spring))
                        : Mathf.Clamp01(Mathf.Lerp(0.08f, 0.92f, spring));
                    float pullFactor = 1f - Mathf.Exp(-n.effPullRate * dt);

                    Vector3 boneOrigin = n.transform.position;
                    float worldScale = Mathf.Max(0.001f, n.transform.lossyScale.y);
                    float worldLen = n.boneLength * worldScale;
                    Vector3 restDirWorld = n.transform.TransformDirection(n.restBoneDirLocal).normalized;
                    Vector3 restTipWorld = boneOrigin + restDirWorld * worldLen;

                    if (!n.initialized)
                    {
                        n.curTipWorld = restTipWorld;
                        n.prevTipWorld = restTipWorld;
                        n.prevParentPos = boneOrigin;
                        n.initialized = true;
                        continue;
                    }

                    // Apply immobile: shift tip along with bone origin motion to dampen body translation jiggle
                    Vector3 originDelta = boneOrigin - n.prevParentPos;
                    if (originDelta.sqrMagnitude > 1.0f)
                    {
                        // Teleport / scene change guard
                        n.curTipWorld = restTipWorld;
                        n.prevTipWorld = restTipWorld;
                        n.prevParentPos = boneOrigin;
                        continue;
                    }

                    if (immobile > 0.001f)
                    {
                        Vector3 shift = originDelta * immobile;
                        n.curTipWorld += shift;
                        n.prevTipWorld += shift;
                    }
                    n.prevParentPos = boneOrigin;

                    // Verlet velocity integration
                    Vector3 velocity = (n.curTipWorld - n.prevTipWorld) * damping;
                    n.prevTipWorld = n.curTipWorld;
                    Vector3 nextTip = n.curTipWorld + velocity;

                    // Gravity (with VRC gravityFalloff when bone already points downwards/upwards)
                    if (Mathf.Abs(gravity) > 0.0001f)
                    {
                        float upAlign = Mathf.Abs(Vector3.Dot(restDirWorld, Vector3.up));
                        float gEff = gravity * (1f - n.effGravityFalloff * upAlign);
                        nextTip += Vector3.down * (gEff * worldLen * 9.81f * dt * dt * 2.5f);
                    }

                    // Pull toward rest pose
                    nextTip = Vector3.Lerp(nextTip, restTipWorld, pullFactor);

                    // Enforce rigid bone length
                    Vector3 dir = nextTip - boneOrigin;
                    float dist = dir.magnitude;
                    dir = dist > 0.00001f ? (dir / dist) : restDirWorld;

                    // Apply VRChat rotation limits (1=Angle/Cone, 2=Hinge, 3=Polar) with limitRotation frame
                    if (pb.limitType > 0)
                    {
                        Quaternion limitFrameWorld = n.transform.rotation * n.limitFrameLocal;
                        dir = ApplyRotationLimit(dir, limitFrameWorld, pb.limitType, n.effMaxAngleX, n.effMaxAngleZ);
                    }

                    nextTip = boneOrigin + dir * worldLen;

                    // Resolve VRCPhysBoneColliders
                    if (useColliders && pb.allowCollision && chain.colliders.Count > 0)
                    {
                        float boneRad = n.effRadius * worldScale;
                        for (int k = 0; k < chain.colliders.Count; k++)
                        {
                            nextTip = ResolveCollider(nextTip, boneRad, chain.colliders[k]);
                        }
                        Vector3 postDir = nextTip - boneOrigin;
                        float postDist = postDir.magnitude;
                        dir = postDist > 0.00001f ? (postDir / postDist) : restDirWorld;
                        nextTip = boneOrigin + dir * worldLen;
                    }

                    // Floor plane collider (keeps the furry tail & dangling accessories brushing smoothly
                    // along the Beat Saber floor instead of clipping underneath y = floorY!)
                    if (useFloorCollider && (chain.isTail || useColliders))
                    {
                        float clearance = chain.isTail
                            ? Mathf.Max(0.055f * worldScale, n.effRadius * worldScale)
                            : Mathf.Max(0.02f * worldScale, n.effRadius * worldScale);
                        float minTipY = floorY + clearance;

                        if (nextTip.y < minTipY)
                        {
                            nextTip = ResolveFloorSlide(boneOrigin, nextTip, worldLen, minTipY, restDirWorld);
                            // Gentle floor-brushing friction so the tail glides naturally over the ground
                            n.prevTipWorld = Vector3.Lerp(n.prevTipWorld, nextTip, 0.30f);

                            Vector3 floorDir = nextTip - boneOrigin;
                            float floorDist = floorDir.magnitude;
                            dir = floorDist > 0.00001f ? (floorDir / floorDist) : restDirWorld;
                            nextTip = boneOrigin + dir * worldLen;
                        }
                    }

                    // Blend with intensity (skip expensive Vector3.Slerp at 1.0x default intensity!)
                    Vector3 finalDir = fullIntensity ? dir : Vector3.Slerp(restDirWorld, dir, clampedIntensity);
                    // Re-enforce floor clamp even after intensity blend so the tail NEVER dips under the floor!
                    Vector3 finalTip = boneOrigin + finalDir * worldLen;
                    if (useFloorCollider && chain.isTail)
                    {
                        float minTipY = floorY + Mathf.Max(0.055f * worldScale, n.effRadius * worldScale);
                        if (finalTip.y < minTipY)
                        {
                            finalTip = ResolveFloorSlide(boneOrigin, finalTip, worldLen, minTipY, restDirWorld);
                            Vector3 fDir = finalTip - boneOrigin;
                            if (fDir.sqrMagnitude > 0.00001f) finalDir = fDir.normalized;
                            finalTip = boneOrigin + finalDir * worldLen;
                        }
                    }

                    Quaternion deltaWorld = Quaternion.FromToRotation(restDirWorld, finalDir);
                    n.transform.rotation = deltaWorld * n.transform.rotation;

                    n.curTipWorld = finalTip;
                }
            }
        }

        /// <summary>
        /// Enforces VRChat PhysBone rotation limits in the bone's precomputed limitRotation frame
        /// (local +Y = limit center, local X = pitch/hinge swing, local Z = yaw).
        /// </summary>
        private static Vector3 ApplyRotationLimit(
            Vector3 worldDir,
            Quaternion limitFrameWorld,
            int limitType,
            float maxAngleX,
            float maxAngleZ)
        {
            Vector3 localDir = Quaternion.Inverse(limitFrameWorld) * worldDir;
            float mag = localDir.magnitude;
            if (mag < 0.00001f) return limitFrameWorld * Vector3.up;
            localDir /= mag;

            if (limitType == 1) // Angle (Cone)
            {
                float angle = Vector3.Angle(Vector3.up, localDir);
                if (angle > maxAngleX && angle > 0.001f)
                {
                    Vector3 axis = Vector3.Cross(Vector3.up, localDir);
                    if (axis.sqrMagnitude > 0.00001f)
                    {
                        localDir = (Quaternion.AngleAxis(maxAngleX, axis.normalized) * Vector3.up).normalized;
                    }
                    else
                    {
                        localDir = Vector3.up;
                    }
                }
            }
            else if (limitType == 2) // Hinge (single-axis swing in X-Y plane)
            {
                float xySq = localDir.x * localDir.x + localDir.y * localDir.y;
                if (xySq < 0.000001f)
                {
                    localDir = Vector3.up;
                }
                else
                {
                    float swingDeg = Mathf.Atan2(localDir.x, localDir.y) * Mathf.Rad2Deg;
                    swingDeg = Mathf.Clamp(swingDeg, -maxAngleX, maxAngleX);
                    float rad = swingDeg * Mathf.Deg2Rad;
                    localDir = new Vector3(Mathf.Sin(rad), Mathf.Cos(rad), 0f);
                }
            }
            else if (limitType == 3) // Polar (separate pitch maxAngleX and yaw maxAngleZ)
            {
                float maxPitch = Mathf.Clamp(maxAngleX, 0f, 175f);
                float maxYaw = Mathf.Clamp(maxAngleZ, 0f, 89.5f);

                float yawDeg = Mathf.Asin(Mathf.Clamp(localDir.x, -1f, 1f)) * Mathf.Rad2Deg;
                float pitchDeg = Mathf.Atan2(localDir.z, localDir.y) * Mathf.Rad2Deg;

                yawDeg = Mathf.Clamp(yawDeg, -maxYaw, maxYaw);
                pitchDeg = Mathf.Clamp(pitchDeg, -maxPitch, maxPitch);

                float yawRad = yawDeg * Mathf.Deg2Rad;
                float pitchRad = pitchDeg * Mathf.Deg2Rad;
                float cosYaw = Mathf.Cos(yawRad);
                localDir = new Vector3(
                    Mathf.Sin(yawRad),
                    cosYaw * Mathf.Cos(pitchRad),
                    cosYaw * Mathf.Sin(pitchRad));
            }

            return (limitFrameWorld * localDir).normalized;
        }

        private static Vector3 ResolveCollider(Vector3 point, float boneRadius, RuntimeCollider col)
        {
            if (col.root == null) return point;

            if (col.shapeType == 2) // Plane
            {
                Vector3 toPt = point - col.worldCenter;
                float signedDist = Vector3.Dot(toPt, col.worldAxis);
                if (signedDist < boneRadius)
                {
                    point += col.worldAxis * (boneRadius - signedDist);
                }
                return point;
            }

            Vector3 closest = col.worldCenter;
            if (col.shapeType == 1 && col.worldHalfSegment > 0.0001f) // Capsule
            {
                Vector3 a = col.worldCenter - col.worldAxis * col.worldHalfSegment;
                Vector3 b = col.worldCenter + col.worldAxis * col.worldHalfSegment;
                Vector3 ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / Mathf.Max(0.00001f, ab.sqrMagnitude));
                closest = a + ab * t;
            }

            Vector3 diff = point - closest;
            float dist = diff.magnitude;

            if (!col.insideBounds)
            {
                float minDist = col.worldRadius + boneRadius;
                if (dist < minDist)
                {
                    Vector3 normal = dist > 0.0001f ? (diff / dist) : Vector3.up;
                    point = closest + normal * minDist;
                }
            }
            else
            {
                float maxDist = Mathf.Max(0.001f, col.worldRadius - boneRadius);
                if (dist > maxDist && dist > 0.0001f)
                {
                    point = closest + (diff / dist) * maxDist;
                }
            }

            return point;
        }

        /// <summary>
        /// Projects a bone tip onto the horizontal floor plane y = minY while preserving exact
        /// rigid bone length around boneOrigin (when reachable), so the furry tail brushes smoothly
        /// along the Beat Saber platform without clipping through the ground.
        /// </summary>
        private static Vector3 ResolveFloorSlide(
            Vector3 boneOrigin,
            Vector3 tip,
            float boneLen,
            float minY,
            Vector3 fallbackDir)
        {
            if (tip.y >= minY) return tip;

            float dy = minY - boneOrigin.y;
            if (Mathf.Abs(dy) >= boneLen * 0.999f)
            {
                // Origin is too low or too high relative to minY: push straight upward
                return boneOrigin + Vector3.up * boneLen;
            }

            float horizLen = Mathf.Sqrt(Mathf.Max(0f, boneLen * boneLen - dy * dy));
            Vector3 horiz = new Vector3(tip.x - boneOrigin.x, 0f, tip.z - boneOrigin.z);
            if (horiz.sqrMagnitude < 0.00001f)
            {
                horiz = new Vector3(fallbackDir.x, 0f, fallbackDir.z);
                if (horiz.sqrMagnitude < 0.00001f) horiz = Vector3.back;
            }
            horiz.Normalize();

            return new Vector3(
                boneOrigin.x + horiz.x * horizLen,
                minY,
                boneOrigin.z + horiz.z * horizLen);
        }
    }
}
