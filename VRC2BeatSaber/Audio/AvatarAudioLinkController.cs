using System.Collections.Generic;
using UnityEngine;
using VRC2BeatSaber.Configuration;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// Zero-GC, zero-hard-dependency VRChat-style AudioLink light engine for Beat Saber 1.40.8!
    /// Reads live map & menu music via AudioListener + active AudioSource FFT fallback with rolling
    /// beat-floor transient detection (so loud EDM/rock maps flash sharply on every kick & drop),
    /// supports an instant 128 BPM Menu Demo Test mode, publishes global shader uniforms
    /// (_VrcBsAudioBands, _VrcBsAudioGlobalIntensity), and drives genuine VRChat neon light contrast
    /// (dark at silence -> blinding white-hot HDR neon + Beat Saber Bloom halo + colored neon rim light)
    /// on both newly exported and legacy .vrcbs bundles.
    /// </summary>
    public class AvatarAudioLinkController : MonoBehaviour
    {
        private const int SpectrumSize = 64;
        private const float SampleInterval = 1f / 60f;
        private const float AudioSourceScanInterval = 2.0f;

        private static readonly int GlobalBandsId = Shader.PropertyToID("_VrcBsAudioBands");
        private static readonly int GlobalIntensityId = Shader.PropertyToID("_VrcBsAudioGlobalIntensity");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissionBloomId = Shader.PropertyToID("_EmissionBloom");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimIntensityId = Shader.PropertyToID("_RimIntensity");
        private static readonly int AudioLinkEnabledId = Shader.PropertyToID("_AudioLinkEnabled");

        // Vibrant VRChat AudioLink theme palette (Bass=Magenta, LowMid=Cyan, HighMid=Lime, Treble=Electric Violet)
        private static readonly Color[] BandNeonColors =
        {
            new Color(1.00f, 0.06f, 0.92f, 1f), // 0: Bass    (Hot Magenta)
            new Color(0.04f, 0.92f, 1.00f, 1f), // 1: LowMid  (Neon Cyan)
            new Color(0.45f, 1.00f, 0.10f, 1f), // 2: HighMid (Acid Lime)
            new Color(0.70f, 0.35f, 1.00f, 1f)  // 3: Treble  (Electric Violet)
        };

        private struct EmissiveTarget
        {
            public Material material;
            public float baseStrength;
            public Color baseColor;
            public Color neonHue;
            public float baseBloom;
            public Color baseRimColor;
            public float baseRimIntensity;
            public bool hasEmissionColor;
            public bool hasRimColor;
            public bool hasRimIntensity;
            public bool isEmissiveLight;
            public int bandIndex; // 0=Bass, 1=LowMid, 2=HighMid, 3=Treble
        }

        private readonly float[] _spectrum = new float[SpectrumSize];
        private readonly List<EmissiveTarget> _legacyEmissiveTargets = new List<EmissiveTarget>();

        private AudioSource _cachedMusicSource;
        private float _sourceScanTimer;

        private float _bass, _lowMid, _highMid, _treble;
        private float _bassFloor, _lowMidFloor, _highMidFloor, _trebleFloor;
        private float _peakEnvelope = 0.002f;
        private float _sampleTimer;
        private float _demoPhase;
        private bool _wasDisabled;

        public float Bass => _bass;
        public float LowMid => _lowMid;
        public float HighMid => _highMid;
        public float Treble => _treble;
        public int ReactiveMaterialCount { get; private set; }
        public bool DemoTestActive { get; set; }

        public void Initialize()
        {
            _legacyEmissiveTargets.Clear();
            ReactiveMaterialCount = 0;

            var seen = new HashSet<Material>();
            int bandCycle = 0;

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (var mat in r.materials)
                {
                    if (mat == null || !seen.Add(mat)) continue;

                    // New VRCBS/BeatSaberToon shader natively evaluates VRChat AudioLink waves & HDR glow on GPU
                    if (mat.HasProperty(AudioLinkEnabledId) && mat.GetFloat(AudioLinkEnabledId) > 0.5f)
                    {
                        if (mat.HasProperty(EmissionMapId) && mat.GetTexture(EmissionMapId) == null)
                        {
                            mat.SetTexture(EmissionMapId, Texture2D.whiteTexture);
                        }
                        ReactiveMaterialCount++;
                        continue;
                    }

                    // Backwards-compatible VRChat-style neon light pulse for existing .vrcbs bundles!
                    bool hasEmStr = mat.HasProperty(EmissionStrengthId);
                    bool hasEmCol = mat.HasProperty(EmissionColorId);
                    Color baseCol = hasEmCol ? mat.GetColor(EmissionColorId) : Color.black;
                    float baseStr = hasEmStr ? mat.GetFloat(EmissionStrengthId) : 0f;
                    bool isRealEmissive = hasEmStr && baseStr > 0.01f && baseCol.maxColorComponent > 0.02f;

                    string lower = (mat.name ?? "").ToLowerInvariant();
                    bool isScreen = lower.Contains("midscreen") || lower.Contains("screen");
                    bool isOutfitMaterial = lower.Contains("ultra") || lower.Contains("belt")
                                            || lower.Contains("glass") || lower.Contains("visor")
                                            || isScreen || lower.Contains("jacket");

                    // Enable glowing equalizer emission on chest screen (e.g. Ultra_MidScreen) even in older bundles
                    if (!isRealEmissive && isScreen && hasEmStr && hasEmCol)
                    {
                        if (mat.HasProperty(EmissionMapId) && mat.GetTexture(EmissionMapId) == null)
                            mat.SetTexture(EmissionMapId, Texture2D.whiteTexture);
                        baseCol = BandNeonColors[1];
                        baseStr = 1.0f;
                        isRealEmissive = true;
                    }

                    bool hasRimCol = mat.HasProperty(RimColorId);
                    bool hasRimInt = mat.HasProperty(RimIntensityId);

                    if (isRealEmissive || (isOutfitMaterial && hasRimInt))
                    {
                        int band = 0;
                        if (lower.Contains("glass") || lower.Contains("visor") || lower.Contains("transparent"))
                            band = 2; // HighMid / Vocals (Lime)
                        else if (lower.Contains("belt") || lower.Contains("lower") || lower.Contains("shoe"))
                            band = 0; // Bass / Kicks (Magenta)
                        else if (lower.Contains("upper") || lower.Contains("jacket") || isScreen)
                            band = 1; // LowMid / Synth (Cyan)
                        else
                            band = (bandCycle++) & 3;

                        // Normalize HDR emission color to its pure neon hue so silence can truly dim to OFF (0.03)
                        // instead of staying clamped at 1.0!
                        Color neonHue = BandNeonColors[band];
                        if (isRealEmissive && baseCol.maxColorComponent > 0.02f)
                        {
                            float invMax = 1f / baseCol.maxColorComponent;
                            neonHue = new Color(
                                Mathf.Clamp01(baseCol.r * invMax),
                                Mathf.Clamp01(baseCol.g * invMax),
                                Mathf.Clamp01(baseCol.b * invMax),
                                1f);
                        }

                        _legacyEmissiveTargets.Add(new EmissiveTarget
                        {
                            material = mat,
                            baseStrength = isRealEmissive ? baseStr : 0f,
                            baseColor = baseCol,
                            neonHue = neonHue,
                            baseBloom = mat.HasProperty(EmissionBloomId) ? mat.GetFloat(EmissionBloomId) : 0.25f,
                            baseRimColor = hasRimCol ? mat.GetColor(RimColorId) : Color.white,
                            baseRimIntensity = hasRimInt ? mat.GetFloat(RimIntensityId) : 0.22f,
                            hasEmissionColor = isRealEmissive && hasEmCol,
                            hasRimColor = hasRimCol,
                            hasRimIntensity = hasRimInt,
                            isEmissiveLight = isRealEmissive,
                            bandIndex = band
                        });
                        ReactiveMaterialCount++;
                    }
                }
            }
        }

        private void OnDisable()
        {
            RestoreDefaults();
        }

        private void OnDestroy()
        {
            RestoreDefaults();
        }

        private void LateUpdate()
        {
            var cfg = PluginConfig.Instance;
            bool enabled = DemoTestActive || cfg == null || cfg.EnableAudioLink;
            float intensity = cfg != null ? Mathf.Clamp(cfg.AudioLinkIntensity, 0f, 2.5f) : 1.0f;

            if (!enabled || intensity <= 0.001f)
            {
                if (!_wasDisabled)
                {
                    RestoreDefaults();
                    _wasDisabled = true;
                }
                return;
            }
            _wasDisabled = false;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);

            if (DemoTestActive)
            {
                // 128 BPM synthetic 4-band beat demo so user can verify AudioLink lighting live in the 3D Mirror!
                UpdateDemoBeat(dt);
            }
            else
            {
                _sampleTimer += dt;
                if (_sampleTimer >= SampleInterval)
                {
                    _sampleTimer = 0f;
                    SampleAudioBands(dt);
                }
            }

            // Publish global AudioLink bands to all VRCBS/BeatSaberToon shaders
            Shader.SetGlobalVector(GlobalBandsId, new Vector4(_bass, _lowMid, _highMid, _treble));
            Shader.SetGlobalFloat(GlobalIntensityId, intensity);

            // Drive VRChat-style dark-to-blinding-neon light contrast + Beat Saber bloom halo + neon rim light
            int legacyCount = _legacyEmissiveTargets.Count;
            for (int i = 0; i < legacyCount; i++)
            {
                var target = _legacyEmissiveTargets[i];
                if (target.material == null) continue;

                float bandVal = target.bandIndex == 0 ? _bass
                              : target.bandIndex == 1 ? _lowMid
                              : target.bandIndex == 2 ? _highMid
                              : _treble;

                // Sharp light punch curve: near-dark at rest -> blinding HDR neon flash on beat!
                float shaped = Mathf.Pow(Mathf.Clamp01(bandVal), 1.35f);
                float punch = shaped * intensity;
                Color themeColor = BandNeonColors[target.bandIndex];

                if (target.isEmissiveLight)
                {
                    // Progressive VRChat contrast: responds smoothly across 0.05..2.5 intensity slider
                    float emStr = Mathf.Clamp(0.03f + punch * 1.45f, 0.02f, 3.6f);
                    target.material.SetFloat(EmissionStrengthId, emStr);

                    if (target.hasEmissionColor)
                    {
                        float coreHeat = Mathf.Clamp01((punch - 1.1f) * 0.45f);
                        Color flashHue = Color.Lerp(target.neonHue, Color.white, coreHeat * 0.55f);
                        float hdrMult = Mathf.Clamp(0.06f + punch * 1.35f, 0.04f, 4.0f);
                        target.material.SetColor(EmissionColorId, flashHue * hdrMult);
                    }

                    if (target.material.HasProperty(EmissionBloomId))
                    {
                        target.material.SetFloat(EmissionBloomId, Mathf.Clamp01(punch * 0.65f));
                    }
                }

                // Colored VRChat club-light Fresnel rim reflection bouncing across outfit edges!
                if (target.hasRimIntensity)
                {
                    float rimVal = Mathf.Clamp(target.baseRimIntensity * 0.55f + punch * 0.75f, 0.08f, 2.0f);
                    target.material.SetFloat(RimIntensityId, rimVal);
                }
                if (target.hasRimColor)
                {
                    Color rimNeon = Color.Lerp(target.baseRimColor, target.isEmissiveLight ? target.neonHue : themeColor, Mathf.Clamp01(punch * 0.75f));
                    target.material.SetColor(RimColorId, rimNeon * (1f + Mathf.Clamp(punch * 0.55f, 0f, 1.4f)));
                }
            }
        }

        private void UpdateDemoBeat(float dt)
        {
            // 128 BPM = 2.1333 beats/sec with crisp dark-to-bright strobe separation
            _demoPhase += dt * (128f / 60f);
            if (_demoPhase > 1000f) _demoPhase -= 1000f;

            float beatFrac = _demoPhase - Mathf.Floor(_demoPhase);
            float halfBeatFrac = (_demoPhase * 2f) - Mathf.Floor(_demoPhase * 2f);
            float offBeatFrac = (_demoPhase + 0.5f) - Mathf.Floor(_demoPhase + 0.5f);

            _bass = Mathf.Pow(1f - beatFrac, 3.4f);                                       // Punchy kick flash on every beat
            _lowMid = Mathf.Pow(1f - offBeatFrac, 2.8f) * 0.95f;                          // Snare/clap flash on off-beats
            _highMid = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(_demoPhase * Mathf.PI), 2.2f);   // Smooth pulsing neon wave
            _treble = Mathf.Pow(1f - halfBeatFrac, 3.8f) * 0.90f;                         // Crisp hi-hat sparkle
        }

        private void SampleAudioBands(float dt)
        {
            // 1. Primary: global Unity AudioListener FFT (captures Beat Saber gameplay + menu music)
            AudioListener.GetSpectrumData(_spectrum, 0, FFTWindow.Hanning);
            EvaluateFourBands(_spectrum, out float rawBass, out float rawLowMid, out float rawHighMid, out float rawTreble);
            float frameMax = Mathf.Max(Mathf.Max(rawBass, rawLowMid), Mathf.Max(rawHighMid, rawTreble));

            // 2. Fallback: if AudioListener returned silence, sample the active playing AudioSource directly
            if (frameMax < 0.00008f)
            {
                _sourceScanTimer += dt;
                if (_cachedMusicSource == null || !_cachedMusicSource.isPlaying)
                {
                    if (_sourceScanTimer >= AudioSourceScanInterval)
                    {
                        _sourceScanTimer = 0f;
                        _cachedMusicSource = FindBestPlayingMusicSource();
                    }
                }

                if (_cachedMusicSource != null && _cachedMusicSource.isPlaying)
                {
                    _cachedMusicSource.GetSpectrumData(_spectrum, 0, FFTWindow.Hanning);
                    EvaluateFourBands(_spectrum, out rawBass, out rawLowMid, out rawHighMid, out rawTreble);
                    frameMax = Mathf.Max(Mathf.Max(rawBass, rawLowMid), Mathf.Max(rawHighMid, rawTreble));
                }
            }

            // Sensitive auto-gain floor (0.0012) + rolling per-band ambient floor subtraction
            // so even loud continuous Beat Saber EDM/rock maps pulse dramatically on every kick & snare!
            float envSpeed = frameMax > _peakEnvelope ? 9.0f : 0.85f;
            _peakEnvelope = Mathf.Lerp(_peakEnvelope, Mathf.Max(0.0012f, frameMax), 1f - Mathf.Exp(-envSpeed * dt));
            float invPeak = 1f / Mathf.Max(0.0012f, _peakEnvelope);

            float normBass = frameMax > 0.00005f ? Mathf.Clamp01(rawBass * invPeak) : 0f;
            float normLow = frameMax > 0.00005f ? Mathf.Clamp01(rawLowMid * invPeak) : 0f;
            float normHigh = frameMax > 0.00005f ? Mathf.Clamp01(rawHighMid * invPeak) : 0f;
            float normTreble = frameMax > 0.00005f ? Mathf.Clamp01(rawTreble * invPeak) : 0f;

            float floorLerp = 1f - Mathf.Exp(-2.0f * dt);
            _bassFloor = Mathf.Lerp(_bassFloor, normBass, floorLerp);
            _lowMidFloor = Mathf.Lerp(_lowMidFloor, normLow, floorLerp);
            _highMidFloor = Mathf.Lerp(_highMidFloor, normHigh, floorLerp);
            _trebleFloor = Mathf.Lerp(_trebleFloor, normTreble, floorLerp);

            // Blend 65% beat-transient contrast + 35% raw energy for crisp VRChat AudioLink light flashes!
            float targetBass = ComputeBeatPulse(normBass, _bassFloor);
            float targetLowMid = ComputeBeatPulse(normLow, _lowMidFloor);
            float targetHighMid = ComputeBeatPulse(normHigh, _highMidFloor);
            float targetTreble = ComputeBeatPulse(normTreble, _trebleFloor);

            float attack = 1f - Mathf.Exp(-36f * dt);
            float release = 1f - Mathf.Exp(-14f * dt);

            _bass = Mathf.Lerp(_bass, targetBass, targetBass > _bass ? attack : release);
            _lowMid = Mathf.Lerp(_lowMid, targetLowMid, targetLowMid > _lowMid ? attack : release);
            _highMid = Mathf.Lerp(_highMid, targetHighMid, targetHighMid > _highMid ? attack : release);
            _treble = Mathf.Lerp(_treble, targetTreble, targetTreble > _treble ? attack : release);
        }

        private static float ComputeBeatPulse(float norm, float floor)
        {
            if (norm <= 0.001f) return 0f;
            float transient = Mathf.Clamp01((norm - floor * 0.72f) * 2.4f);
            float energy = Mathf.Sqrt(norm);
            return Mathf.Clamp01(transient * 0.65f + energy * 0.35f);
        }

        private static AudioSource FindBestPlayingMusicSource()
        {
            AudioSource best = null;
            float bestScore = 0f;
            var sources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
            for (int i = 0; i < sources.Length; i++)
            {
                var src = sources[i];
                if (src == null || !src.isPlaying || src.clip == null || src.mute || src.volume <= 0.01f)
                    continue;
                float score = src.clip.length * src.volume;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = src;
                }
            }
            return best;
        }

        /// <summary>
        /// Splits a 64-bin FFT spectrum into the 4 VRChat AudioLink frequency bands
        /// (Bass, LowMid, HighMid, Treble) with perceptual treble weighting.
        /// </summary>
        private static void EvaluateFourBands(
            float[] spectrum,
            out float bass,
            out float lowMid,
            out float highMid,
            out float treble)
        {
            bass = lowMid = highMid = treble = 0f;
            if (spectrum == null || spectrum.Length < 32) return;

            int len = spectrum.Length;
            float s0 = 0f, s1 = 0f, s2 = 0f, s3 = 0f;

            // Band 0: Bass (bins 1..3)
            for (int i = 1; i <= 3 && i < len; i++) s0 += spectrum[i];
            bass = (s0 / 3f) * 1.0f;

            // Band 1: LowMid (bins 4..9)
            for (int i = 4; i <= 9 && i < len; i++) s1 += spectrum[i];
            lowMid = (s1 / 6f) * 1.45f;

            // Band 2: HighMid (bins 10..21)
            for (int i = 10; i <= 21 && i < len; i++) s2 += spectrum[i];
            highMid = (s2 / 12f) * 2.2f;

            // Band 3: Treble (bins 22..47)
            int tCount = 0;
            for (int i = 22; i < 48 && i < len; i++) { s3 += spectrum[i]; tCount++; }
            treble = tCount > 0 ? (s3 / tCount) * 3.4f : 0f;
        }

        private void RestoreDefaults()
        {
            _bass = _lowMid = _highMid = _treble = 0f;
            _bassFloor = _lowMidFloor = _highMidFloor = _trebleFloor = 0f;
            Shader.SetGlobalVector(GlobalBandsId, Vector4.zero);
            Shader.SetGlobalFloat(GlobalIntensityId, 0f);

            for (int i = 0; i < _legacyEmissiveTargets.Count; i++)
            {
                var target = _legacyEmissiveTargets[i];
                if (target.material == null) continue;
                if (target.isEmissiveLight)
                {
                    target.material.SetFloat(EmissionStrengthId, target.baseStrength);
                    if (target.hasEmissionColor)
                        target.material.SetColor(EmissionColorId, target.baseColor);
                    if (target.material.HasProperty(EmissionBloomId))
                        target.material.SetFloat(EmissionBloomId, target.baseBloom);
                }
                if (target.hasRimIntensity)
                    target.material.SetFloat(RimIntensityId, target.baseRimIntensity);
                if (target.hasRimColor)
                    target.material.SetColor(RimColorId, target.baseRimColor);
            }
        }
    }
}
