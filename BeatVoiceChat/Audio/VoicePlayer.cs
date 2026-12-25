using System;
using UnityEngine;

namespace BeatVoiceChat.Audio
{
    /// <summary>
    /// Per-remote-player jitter-buffered AudioSource with real-time resampling and volume/mute control.
    /// </summary>
    internal sealed class VoicePlayer : MonoBehaviour
    {
        private const int RingBufferCapacity = 16000; // 1 second at 16 kHz
        private const int JitterBufferSamples = 640;   // 40 ms pre-buffer

        private readonly object _lock = new();
        private readonly float[] _ringBuffer = new float[RingBufferCapacity];
        private int _writePos;
        private int _readPos;
        private int _available;
        private bool _buffering = true;

        private float _resamplePhase;
        private float _lastSample;
        private int _inputSampleRate = 16000;
        private int _outputSampleRate = 48000;
        private float _lastPacketTime;

        private AudioSource _audioSource = null!;

        public string UserId { get; private set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public float Volume { get; set; } = 1.0f;
        public bool Muted { get; set; }
        public bool IsSpeaking => !Muted && (Time.realtimeSinceStartup - _lastPacketTime) < 0.35f;

        public void Setup(string userId, string userName)
        {
            UserId = userId;
            UserName = userName;
            _outputSampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.spatialBlend = 0f; // 2D voice audio
            _audioSource.bypassEffects = true;
            _audioSource.bypassListenerEffects = true;
            _audioSource.bypassReverbZones = true;
            _audioSource.priority = 0;
            _audioSource.volume = 1.0f;

            // Silent 1-second clip so OnAudioFilterRead runs continuously
            var silentClip = AudioClip.Create($"BVC_Silent_{userId}", _outputSampleRate, 1, _outputSampleRate, false);
            _audioSource.clip = silentClip;
            _audioSource.loop = true;
            _audioSource.Play();
        }

        public void PushSamples(float[] samples, int count, int sampleRate)
        {
            if (count <= 0) return;

            _inputSampleRate = sampleRate > 0 ? sampleRate : 16000;
            _lastPacketTime = Time.realtimeSinceStartup;

            lock (_lock)
            {
                for (int i = 0; i < count; i++)
                {
                    if (_available >= RingBufferCapacity)
                    {
                        // Drop oldest sample on overflow
                        _readPos = (_readPos + 1) % RingBufferCapacity;
                        _available--;
                    }
                    _ringBuffer[_writePos] = samples[i];
                    _writePos = (_writePos + 1) % RingBufferCapacity;
                    _available++;
                }
            }
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (Muted || Volume <= 0.001f)
            {
                lock (_lock)
                {
                    _available = 0;
                    _readPos = _writePos;
                    _buffering = true;
                }
                Array.Clear(data, 0, data.Length);
                return;
            }

            float step = (float)_inputSampleRate / _outputSampleRate;
            float vol = Volume;
            int frames = data.Length / channels;

            lock (_lock)
            {
                if (_buffering)
                {
                    if (_available < JitterBufferSamples)
                    {
                        Array.Clear(data, 0, data.Length);
                        return;
                    }
                    _buffering = false;
                }

                for (int f = 0; f < frames; f++)
                {
                    float sample = 0f;
                    if (_available > 0)
                    {
                        int nextIdx = (_readPos + 1) % RingBufferCapacity;
                        float s0 = _ringBuffer[_readPos];
                        float s1 = _available > 1 ? _ringBuffer[nextIdx] : s0;
                        sample = Mathf.Lerp(s0, s1, _resamplePhase) * vol;

                        _resamplePhase += step;
                        while (_resamplePhase >= 1f && _available > 0)
                        {
                            _resamplePhase -= 1f;
                            _lastSample = _ringBuffer[_readPos];
                            _readPos = (_readPos + 1) % RingBufferCapacity;
                            _available--;
                        }
                    }
                    else
                    {
                        _buffering = true;
                        _lastSample *= 0.9f;
                        sample = _lastSample * vol;
                    }

                    sample = Math.Clamp(sample, -1f, 1f);
                    for (int c = 0; c < channels; c++)
                    {
                        data[f * channels + c] = sample;
                    }
                }
            }
        }
    }
}
