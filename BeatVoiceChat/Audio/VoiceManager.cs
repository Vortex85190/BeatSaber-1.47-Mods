using System;
using System.Collections.Generic;
using System.Linq;
using BeatVoiceChat.Configuration;
using BeatVoiceChat.Networking;
using MultiplayerCore.Networking;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.XR;
using Zenject;
#if BS_1_47
using SessionMgr = IBeatSaberMultiplayerSessionManager;
#else
using SessionMgr = IMultiplayerSessionManager;
#endif

namespace BeatVoiceChat.Audio
{
    public readonly struct RemotePlayerVoiceInfo
    {
        public readonly string UserId;
        public readonly string UserName;
        public readonly bool IsSpeaking;
        public readonly float Volume;
        public readonly bool Muted;

        public RemotePlayerVoiceInfo(string userId, string userName, bool isSpeaking, float volume, bool muted)
        {
            UserId = userId;
            UserName = userName;
            IsSpeaking = isSpeaking;
            Volume = volume;
            Muted = muted;
        }
    }

    internal sealed class VoiceManager : IInitializable, ITickable, IDisposable
    {
        private const int TargetSampleRate = 16000;
        private const int FrameSamples = 320; // 20 ms at 16 kHz

        private readonly SessionMgr _sessionManager;
        private readonly MpPacketSerializer _packetSerializer;
        private readonly SiraLog _log;

        private readonly Dictionary<string, VoicePlayer> _players = new();
        private readonly List<float> _resampleBuffer = new(2048);
        private readonly float[] _frameFloat = new float[FrameSamples];
        private readonly byte[] _frameEncoded = new byte[FrameSamples];
        private readonly float[] _decodeBuffer = new float[VoicePacket.MaxFrameBytes];

        private GameObject? _rootObject;
        private AudioClip? _micClip;
        private string? _activeMicDevice;
        private int _micSampleRate = 48000;
        private int _lastMicPos;
        private float[] _micReadBuffer = new float[4800];
        private uint _sequence;
        private float _vadHangoverTimer;
        private float _resampleAccum;

        public float CurrentMicLevel { get; private set; }
        public bool IsTransmitting { get; private set; }
        public bool IsInMultiplayerSession => _sessionManager.isConnected;

        public event Action? PlayersChanged;

        public VoiceManager(
            SessionMgr sessionManager,
            MpPacketSerializer packetSerializer,
            SiraLog log)
        {
            _sessionManager = sessionManager;
            _packetSerializer = packetSerializer;
            _log = log;
        }

        public void Initialize()
        {
            _rootObject = new GameObject("BeatVoiceChat_AudioRoot");
            UnityEngine.Object.DontDestroyOnLoad(_rootObject);

            _packetSerializer.RegisterCallback<VoicePacket>(OnVoicePacketReceived);
            _sessionManager.playerConnectedEvent += OnPlayerConnected;
            _sessionManager.playerDisconnectedEvent += OnPlayerDisconnected;
            _sessionManager.disconnectedEvent += OnSessionDisconnected;

            if (PluginConfig.Instance.Enabled)
            {
                StartMicrophone();
            }

            _log.Info("BeatVoiceChat VoiceManager initialized.");
        }

        public void Dispose()
        {
            StopMicrophone();

            _packetSerializer.UnregisterCallback<VoicePacket>();
            _sessionManager.playerConnectedEvent -= OnPlayerConnected;
            _sessionManager.playerDisconnectedEvent -= OnPlayerDisconnected;
            _sessionManager.disconnectedEvent -= OnSessionDisconnected;

            foreach (var vp in _players.Values)
            {
                if (vp != null) UnityEngine.Object.Destroy(vp.gameObject);
            }
            _players.Clear();

            if (_rootObject != null)
            {
                UnityEngine.Object.Destroy(_rootObject);
                _rootObject = null;
            }
        }

        public static List<string> GetAvailableMicrophones()
        {
            var list = new List<string> { PluginConfig.DefaultMicOption };
            try
            {
                foreach (var dev in Microphone.devices)
                {
                    if (!string.IsNullOrWhiteSpace(dev) && !list.Contains(dev))
                        list.Add(dev);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Warn($"Failed to enumerate microphones: {ex.Message}");
            }
            return list;
        }

        public void RestartMicrophone()
        {
            StopMicrophone();
            if (PluginConfig.Instance.Enabled)
            {
                StartMicrophone();
            }
        }

        private void StartMicrophone()
        {
            try
            {
                var devices = Microphone.devices;
                if (devices == null || devices.Length == 0)
                {
                    _log.Warn("No microphone devices found.");
                    return;
                }

                string configured = PluginConfig.Instance.MicrophoneDevice;
                string? targetDevice = null;
                if (!string.IsNullOrEmpty(configured) &&
                    !string.Equals(configured, PluginConfig.DefaultMicOption, StringComparison.OrdinalIgnoreCase) &&
                    devices.Contains(configured))
                {
                    targetDevice = configured;
                }

                Microphone.GetDeviceCaps(targetDevice, out int minFreq, out int maxFreq);
                int freq = 48000;
                if (minFreq > 0 && maxFreq > 0)
                {
                    if (TargetSampleRate >= minFreq && TargetSampleRate <= maxFreq)
                        freq = TargetSampleRate;
                    else
                        freq = Math.Clamp(48000, minFreq, maxFreq);
                }

                _micClip = Microphone.Start(targetDevice, true, 1, freq);
                if (_micClip == null)
                {
                    _log.Warn($"Microphone.Start returned null for '{targetDevice ?? "Default"}'.");
                    return;
                }

                _activeMicDevice = targetDevice;
                _micSampleRate = _micClip.frequency > 0 ? _micClip.frequency : freq;
                _lastMicPos = 0;
                _resampleBuffer.Clear();
                _resampleAccum = 0f;

                if (_micReadBuffer.Length < _micSampleRate)
                    _micReadBuffer = new float[_micSampleRate];

                _log.Info($"Microphone started: '{targetDevice ?? "Default"}' @ {_micSampleRate} Hz");
            }
            catch (Exception ex)
            {
                _log.Error($"Failed to start microphone: {ex}");
            }
        }

        private void StopMicrophone()
        {
            try
            {
                if (_micClip != null)
                {
                    Microphone.End(_activeMicDevice);
                    UnityEngine.Object.Destroy(_micClip);
                    _micClip = null;
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Error stopping microphone: {ex.Message}");
            }

            _activeMicDevice = null;
            CurrentMicLevel = 0f;
            IsTransmitting = false;
        }

        public void Tick()
        {
            if (!PluginConfig.Instance.Enabled)
            {
                if (_micClip != null) StopMicrophone();
                return;
            }

            if (_micClip == null || !Microphone.IsRecording(_activeMicDevice))
            {
                return;
            }

            int currentPos = Microphone.GetPosition(_activeMicDevice);
            if (currentPos < 0 || currentPos == _lastMicPos)
                return;

            int samplesAvailable = currentPos >= _lastMicPos
                ? currentPos - _lastMicPos
                : (_micClip.samples - _lastMicPos) + currentPos;

            if (samplesAvailable <= 0)
                return;

            if (samplesAvailable > _micReadBuffer.Length)
                _micReadBuffer = new float[samplesAvailable];

            _micClip.GetData(_micReadBuffer, _lastMicPos);
            _lastMicPos = currentPos;

            float gain = PluginConfig.Instance.MicGain;
            float sumSq = 0f;
            int channels = _micClip.channels > 0 ? _micClip.channels : 1;

            // Downmix to mono & resample to TargetSampleRate (16 kHz)
            float ratio = (float)_micSampleRate / TargetSampleRate;
            int monoFrames = samplesAvailable / channels;

            for (int i = 0; i < monoFrames; i++)
            {
                float s = _micReadBuffer[i * channels] * gain;
                s = Math.Clamp(s, -1f, 1f);
                sumSq += s * s;

                _resampleAccum += 1f;
                if (_resampleAccum >= ratio)
                {
                    _resampleAccum -= ratio;
                    _resampleBuffer.Add(s);
                }
            }

            float rms = monoFrames > 0 ? Mathf.Sqrt(sumSq / monoFrames) : 0f;
            CurrentMicLevel = Mathf.Lerp(CurrentMicLevel, rms, 0.5f);

            bool shouldTransmit = !PluginConfig.Instance.SelfMuted && _sessionManager.isConnected;
            if (shouldTransmit)
            {
                if (PluginConfig.Instance.PushToTalk)
                {
                    shouldTransmit = IsPushToTalkHeld();
                }
                else
                {
                    if (rms >= PluginConfig.Instance.VadThreshold)
                        _vadHangoverTimer = 0.25f;
                    else
                        _vadHangoverTimer = Math.Max(0f, _vadHangoverTimer - Time.unscaledDeltaTime);

                    shouldTransmit = _vadHangoverTimer > 0f;
                }
            }

            IsTransmitting = shouldTransmit;

            while (_resampleBuffer.Count >= FrameSamples)
            {
                if (shouldTransmit)
                {
                    for (int i = 0; i < FrameSamples; i++)
                        _frameFloat[i] = _resampleBuffer[i];

                    MuLawCodec.Encode(_frameFloat, _frameEncoded, 0, FrameSamples);

                    var packet = new VoicePacket
                    {
                        Sequence = _sequence++,
                        SampleRate = TargetSampleRate,
                        Data = _frameEncoded,
                        DataLength = FrameSamples
                    };
                    _sessionManager.SendUnreliable(packet);
                }

                _resampleBuffer.RemoveRange(0, FrameSamples);
            }
        }

        private static bool IsPushToTalkHeld()
        {
            if (Input.GetKey(KeyCode.V))
                return true;

            try
            {
                var leftHand = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                if (leftHand.isValid && leftHand.TryGetFeatureValue(CommonUsages.secondaryButton, out bool yPressed) && yPressed)
                    return true;
            }
            catch
            {
            }

            return false;
        }

        private void OnVoicePacketReceived(VoicePacket packet, IConnectedPlayer sender)
        {
            if (!PluginConfig.Instance.Enabled || PluginConfig.Instance.MuteAllRemote)
                return;

            if (sender == null || sender.isMe || packet.DataLength <= 0)
                return;

            var player = GetOrCreateVoicePlayer(sender);
            if (player.Muted)
                return;

            int count = Math.Min(packet.DataLength, _decodeBuffer.Length);
            MuLawCodec.Decode(packet.Data, 0, count, _decodeBuffer);
            player.PushSamples(_decodeBuffer, count, packet.SampleRate);
        }

        private VoicePlayer GetOrCreateVoicePlayer(IConnectedPlayer connectedPlayer)
        {
            if (_players.TryGetValue(connectedPlayer.userId, out var existing) && existing != null)
            {
                existing.UserName = connectedPlayer.userName;
                return existing;
            }

            var go = new GameObject($"VoicePlayer_{connectedPlayer.userName}_{connectedPlayer.userId}");
            if (_rootObject != null)
                go.transform.SetParent(_rootObject.transform, false);
            else
                UnityEngine.Object.DontDestroyOnLoad(go);

            var vp = go.AddComponent<VoicePlayer>();
            vp.Setup(connectedPlayer.userId, connectedPlayer.userName);

            var cfg = PluginConfig.Instance.GetOrCreatePlayerSettings(connectedPlayer.userId);
            vp.Volume = PluginConfig.Instance.MasterVolume * cfg.Volume;
            vp.Muted = PluginConfig.Instance.MuteAllRemote || cfg.Muted;

            _players[connectedPlayer.userId] = vp;
            return vp;
        }

        private void OnPlayerConnected(IConnectedPlayer player)
        {
            if (player != null && !player.isMe)
            {
                GetOrCreateVoicePlayer(player);
                PlayersChanged?.Invoke();
            }
        }

        private void OnPlayerDisconnected(IConnectedPlayer player)
        {
            if (player != null && _players.TryGetValue(player.userId, out var vp))
            {
                if (vp != null) UnityEngine.Object.Destroy(vp.gameObject);
                _players.Remove(player.userId);
                PlayersChanged?.Invoke();
            }
        }

        private void OnSessionDisconnected(DisconnectedReason reason)
        {
            foreach (var vp in _players.Values)
            {
                if (vp != null) UnityEngine.Object.Destroy(vp.gameObject);
            }
            _players.Clear();
            PlayersChanged?.Invoke();
        }

        public List<RemotePlayerVoiceInfo> GetConnectedPlayers()
        {
            var result = new List<RemotePlayerVoiceInfo>();
            var connected = _sessionManager.connectedPlayers;
            if (connected == null)
                return result;

            foreach (var p in connected)
            {
                if (p == null || p.isMe) continue;
                var vp = GetOrCreateVoicePlayer(p);
                var cfg = PluginConfig.Instance.GetOrCreatePlayerSettings(p.userId);
                result.Add(new RemotePlayerVoiceInfo(
                    p.userId,
                    p.userName,
                    vp.IsSpeaking,
                    cfg.Volume,
                    cfg.Muted));
            }
            return result;
        }

        public void SetPlayerVolume(string userId, float volume)
        {
            volume = Math.Clamp(volume, 0f, 2f);
            var cfg = PluginConfig.Instance.GetOrCreatePlayerSettings(userId);
            cfg.Volume = volume;
            PluginConfig.Instance.Changed();

            if (_players.TryGetValue(userId, out var vp) && vp != null)
            {
                vp.Volume = PluginConfig.Instance.MasterVolume * volume;
            }
        }

        public void SetPlayerMuted(string userId, bool muted)
        {
            var cfg = PluginConfig.Instance.GetOrCreatePlayerSettings(userId);
            cfg.Muted = muted;
            PluginConfig.Instance.Changed();

            if (_players.TryGetValue(userId, out var vp) && vp != null)
            {
                vp.Muted = PluginConfig.Instance.MuteAllRemote || muted;
            }
        }

        public void RefreshAllPlayerVolumes()
        {
            foreach (var kv in _players)
            {
                if (kv.Value == null) continue;
                var cfg = PluginConfig.Instance.GetOrCreatePlayerSettings(kv.Key);
                kv.Value.Volume = PluginConfig.Instance.MasterVolume * cfg.Volume;
                kv.Value.Muted = PluginConfig.Instance.MuteAllRemote || cfg.Muted;
            }
        }
    }
}
