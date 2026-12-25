using System;
using UnityEngine;
using VRC2BeatSaber.Configuration;
using VRC2BeatSaber.Models;

namespace VRC2BeatSaber.Audio
{
    /// <summary>
    /// Real-time Microphone LipSync controller for Beat Saber avatars.
    /// Captures low-latency audio from UnityEngine.Microphone and drives VRChat visemes
    /// (vrc.v_aa, vrc.v_oh, vrc.v_ou, vrc.v_ih, vrc.v_ee, vrc.v_ch, vrc.v_ss)
    /// with automatic Jaw-bone fallback if the avatar has no viseme blendshapes.
    /// </summary>
    public class AvatarLipSyncController : MonoBehaviour
    {
        private const int SampleRate = 16000;
        private const int AnalysisWindow = 256;
        private const float MicSampleInterval = 1f / 30f; // 30 Hz audio sampling avoids 90-144 Hz audio-thread stalls!

        private SkinnedMeshRenderer _faceRenderer;
        private Transform _jawBone;
        private Quaternion _jawRestLocalRot;

        private int _idxAa = -1;
        private int _idxOh = -1;
        private int _idxOu = -1;
        private int _idxIh = -1;
        private int _idxEe = -1;
        private int _idxCh = -1;
        private int _idxSs = -1;

        private AudioClip _micClip;
        private string _activeDevice;
        private bool _micRunning;
        private readonly float[] _samples = new float[AnalysisWindow];

        private float _sampleTimer;
        private float _targetNorm;
        private float _targetZcr;
        private bool _mouthDirty = true;
        private float _curAa, _curOh, _curOu, _curIh, _curEe, _curCh;
        private float _smoothedLevel;

        public float CurrentVoiceLevel => _smoothedLevel;
        public bool HasVisemes => _faceRenderer != null && (_idxAa >= 0 || _idxOh >= 0 || _idxIh >= 0);
        public string ActiveMicrophoneName => _activeDevice ?? "(Défaut)";

        /// <summary>
        /// Maps raw microphone RMS to a normalized 0..1 mouth opening level using a noise gate
        /// and gentle perceptual compression (pow 0.72) with high headroom for quiet VR headset mics.
        /// </summary>
        public static float EvaluateVoiceLevel(float rms, float threshold, float sensitivity)
        {
            float thr = Mathf.Clamp(threshold, 0.0005f, 0.15f);
            float sens = Mathf.Clamp(sensitivity, 0.5f, 25.0f);
            if (rms <= thr) return 0f;

            float raw = (rms - thr) * sens * 18.0f;
            return Mathf.Clamp01(Mathf.Pow(Mathf.Max(0f, raw), 0.72f));
        }

        public void Initialize(VrcBsAvatarManifest manifest)
        {
            _faceRenderer = null;
            _jawBone = null;
            _idxAa = _idxOh = _idxOu = _idxIh = _idxEe = _idxCh = _idxSs = -1;

            if (manifest != null)
            {
                if (!string.IsNullOrEmpty(manifest.bones?.jaw))
                {
                    _jawBone = transform.Find(manifest.bones.jaw);
                    if (_jawBone != null) _jawRestLocalRot = _jawBone.localRotation;
                }

                // 1. Try manifest-mapped LipSync renderer first
                if (!string.IsNullOrEmpty(manifest.lipSyncRendererPath))
                {
                    var tr = transform.Find(manifest.lipSyncRendererPath);
                    if (tr != null) _faceRenderer = tr.GetComponent<SkinnedMeshRenderer>();
                }

                if (_faceRenderer != null && _faceRenderer.sharedMesh != null && manifest.visemes != null)
                {
                    _idxAa = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.aa);
                    _idxOh = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.oh);
                    _idxOu = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ou);
                    _idxIh = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ih);
                    _idxEe = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ee);
                    _idxCh = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ch);
                    _idxSs = FindIndex(_faceRenderer.sharedMesh, manifest.visemes.ss);
                }
            }

            // 2. Fallback auto-discovery directly on SkinnedMeshRenderers (works even on older .vrcbs exports!)
            if (!HasVisemes)
            {
                AutoDiscoverVisemes();
            }

            RefreshMicrophone();
        }

        private void AutoDiscoverVisemes()
        {
            SkinnedMeshRenderer best = null;
            int bestHits = 0;

            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.sharedMesh.blendShapeCount == 0) continue;
                int hits = 0;
                for (int i = 0; i < smr.sharedMesh.blendShapeCount; i++)
                {
                    string n = smr.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n.Contains("vrc.v_") || n.Contains("viseme") || n.Contains("mouth_open") || n.Contains("jaw_open"))
                        hits++;
                }
                if (hits > bestHits)
                {
                    bestHits = hits;
                    best = smr;
                }
            }

            if (best == null || best.sharedMesh == null) return;
            _faceRenderer = best;
            Mesh m = best.sharedMesh;

            _idxAa = FindByKeywords(m, "vrc.v_aa", "viseme_aa", "_aa", "mouth_open", "jaw_open", "a");
            _idxOh = FindByKeywords(m, "vrc.v_oh", "viseme_oh", "_oh", "o");
            _idxOu = FindByKeywords(m, "vrc.v_ou", "viseme_ou", "_ou", "u");
            _idxIh = FindByKeywords(m, "vrc.v_ih", "viseme_ih", "_ih", "i");
            _idxEe = FindByKeywords(m, "vrc.v_e", "viseme_e", "_ee", "e");
            _idxCh = FindByKeywords(m, "vrc.v_ch", "viseme_ch", "_ch");
            _idxSs = FindByKeywords(m, "vrc.v_ss", "viseme_ss", "_ss");
        }

        public void RefreshMicrophone()
        {
            StopMicrophone();

            var cfg = PluginConfig.Instance;
            if (cfg != null && !cfg.EnableLipSync)
                return;

            string[] devices = Microphone.devices;
            if (devices == null || devices.Length == 0)
                return;

            string desired = cfg?.MicrophoneDevice ?? "";
            string chosen = null;
            if (!string.IsNullOrEmpty(desired))
            {
                foreach (var d in devices)
                {
                    if (d.Equals(desired, StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = d;
                        break;
                    }
                }
            }
            if (chosen == null) chosen = devices[0];

            try
            {
                _activeDevice = chosen;
                Microphone.GetDeviceCaps(_activeDevice, out int minFreq, out int maxFreq);
                int freq = SampleRate;
                if (minFreq == 0 && maxFreq == 0) freq = 44100;
                else
                {
                    if (minFreq > 0 && freq < minFreq) freq = minFreq;
                    if (maxFreq > 0 && freq > maxFreq) freq = maxFreq;
                }
                _micClip = Microphone.Start(_activeDevice, true, 1, freq);
                if (_micClip == null && freq != 44100)
                {
                    freq = 44100;
                    _micClip = Microphone.Start(_activeDevice, true, 1, freq);
                }
                _micRunning = _micClip != null;
                Plugin.Log?.Info($"LipSync: micro '{_activeDevice}' @ {freq}Hz (actif={_micRunning}, Visemes={HasVisemes}, Jaw={_jawBone != null})");
            }
            catch (Exception ex)
            {
                Plugin.Log?.Warn($"LipSync: impossible de démarrer le micro '{chosen}' : {ex.Message}");
                _micRunning = false;
            }
        }

        private void StopMicrophone()
        {
            if (_micRunning && !string.IsNullOrEmpty(_activeDevice))
            {
                try
                {
                    if (Microphone.IsRecording(_activeDevice))
                        Microphone.End(_activeDevice);
                }
                catch { /* ignore */ }
            }
            _micRunning = false;
            _micClip = null;
            ResetMouth();
        }

        private void OnDisable()
        {
            StopMicrophone();
        }

        private void OnDestroy()
        {
            StopMicrophone();
        }

        private void LateUpdate()
        {
            var cfg = PluginConfig.Instance;
            if (cfg != null && !cfg.EnableLipSync)
            {
                if (_micRunning) StopMicrophone();
                return;
            }

            if (!_micRunning)
            {
                if (_mouthDirty) ResetMouth();
                return;
            }

            float dt = Time.deltaTime;
            _sampleTimer += dt;
            if (_sampleTimer >= MicSampleInterval)
            {
                _sampleTimer = 0f;
                int micPos = Microphone.GetPosition(_activeDevice);
                if (micPos >= 0 && _micClip != null)
                {
                    int startPos = micPos - AnalysisWindow;
                    if (startPos < 0) startPos += _micClip.samples;

                    if (_micClip.GetData(_samples, startPos))
                    {
                        float sumSq = 0f;
                        int zeroCrossings = 0;
                        float prev = _samples[0];
                        for (int i = 0; i < AnalysisWindow; i++)
                        {
                            float s = _samples[i];
                            sumSq += s * s;
                            if ((s >= 0f && prev < 0f) || (s < 0f && prev >= 0f))
                                zeroCrossings++;
                            prev = s;
                        }

                        float rms = Mathf.Sqrt(sumSq / AnalysisWindow);
                        float threshold = cfg != null ? cfg.LipSyncThreshold : 0.005f;
                        float sensitivity = cfg != null ? cfg.LipSyncSensitivity : 4.0f;

                        _targetNorm = EvaluateVoiceLevel(rms, threshold, sensitivity);
                        _targetZcr = (float)zeroCrossings / AnalysisWindow;
                    }
                }
            }

            // Skip all GPU blendshape uploads when mouth is already completely silent & closed!
            if (_targetNorm <= 0.001f && _smoothedLevel <= 0.002f && !_mouthDirty)
                return;

            float attack = 1f - Mathf.Exp(-24f * dt);
            float release = 1f - Mathf.Exp(-14f * dt);
            _smoothedLevel = Mathf.Lerp(_smoothedLevel, _targetNorm, _targetNorm > _smoothedLevel ? attack : release);

            float targetAa = 0f, targetOh = 0f, targetOu = 0f, targetIh = 0f, targetEe = 0f, targetCh = 0f;
            if (_smoothedLevel > 0.02f)
            {
                if (_targetZcr < 0.08f)
                {
                    targetOh = _smoothedLevel * 0.85f;
                    targetOu = _smoothedLevel * 0.45f;
                    targetAa = _smoothedLevel * 0.30f;
                }
                else if (_targetZcr < 0.16f)
                {
                    targetAa = _smoothedLevel * 1.0f;
                    targetOh = _smoothedLevel * 0.30f;
                }
                else if (_targetZcr < 0.26f)
                {
                    targetEe = _smoothedLevel * 0.75f;
                    targetIh = _smoothedLevel * 0.55f;
                    targetAa = _smoothedLevel * 0.35f;
                }
                else
                {
                    targetCh = _smoothedLevel * 0.80f;
                    targetIh = _smoothedLevel * 0.45f;
                }
            }

            float blend = 1f - Mathf.Exp(-18f * dt);
            _curAa = Mathf.Lerp(_curAa, targetAa, blend);
            _curOh = Mathf.Lerp(_curOh, targetOh, blend);
            _curOu = Mathf.Lerp(_curOu, targetOu, blend);
            _curIh = Mathf.Lerp(_curIh, targetIh, blend);
            _curEe = Mathf.Lerp(_curEe, targetEe, blend);
            _curCh = Mathf.Lerp(_curCh, targetCh, blend);

            float sumActive = _curAa + _curOh + _curOu + _curIh + _curEe + _curCh + _smoothedLevel;
            if (sumActive < 0.003f)
            {
                ResetMouth();
                return;
            }

            _mouthDirty = true;
            ApplyWeights();
        }

        private void ApplyWeights()
        {
            if (_faceRenderer != null && _faceRenderer.sharedMesh != null)
            {
                int bsCount = _faceRenderer.sharedMesh.blendShapeCount;
                if (_idxAa >= 0 && _idxAa < bsCount) _faceRenderer.SetBlendShapeWeight(_idxAa, _curAa * 100f);
                if (_idxOh >= 0 && _idxOh < bsCount) _faceRenderer.SetBlendShapeWeight(_idxOh, _curOh * 100f);
                if (_idxOu >= 0 && _idxOu < bsCount) _faceRenderer.SetBlendShapeWeight(_idxOu, _curOu * 100f);
                if (_idxIh >= 0 && _idxIh < bsCount) _faceRenderer.SetBlendShapeWeight(_idxIh, _curIh * 100f);
                if (_idxEe >= 0 && _idxEe < bsCount) _faceRenderer.SetBlendShapeWeight(_idxEe, _curEe * 100f);
                if (_idxCh >= 0 && _idxCh < bsCount) _faceRenderer.SetBlendShapeWeight(_idxCh, _curCh * 100f);
                if (_idxSs >= 0 && _idxSs < bsCount) _faceRenderer.SetBlendShapeWeight(_idxSs, _curCh * 45f);
            }

            // Fallback jaw rotation if no viseme blendshapes exist
            if (!HasVisemes && _jawBone != null)
            {
                _jawBone.localRotation = _jawRestLocalRot * Quaternion.Euler(_smoothedLevel * 18f, 0f, 0f);
            }
        }

        private void ResetMouth()
        {
            _curAa = _curOh = _curOu = _curIh = _curEe = _curCh = _smoothedLevel = _targetNorm = 0f;
            ApplyWeights();
            _mouthDirty = false;
        }

        private static int FindIndex(Mesh mesh, string name)
        {
            if (mesh == null || string.IsNullOrEmpty(name)) return -1;
            return mesh.GetBlendShapeIndex(name);
        }

        private static int FindByKeywords(Mesh mesh, params string[] keys)
        {
            foreach (string k in keys)
            {
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    string n = mesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n == k || n.EndsWith("." + k) || n.EndsWith(k) || n.Contains(k))
                        return i;
                }
            }
            return -1;
        }
    }
}
