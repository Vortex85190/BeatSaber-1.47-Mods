using System.Runtime.CompilerServices;
using IPA.Config.Stores;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace VRC2BeatSaber.Configuration
{
    public class PluginConfig
    {
        public static PluginConfig Instance { get; set; }

        public virtual bool Enabled { get; set; } = true;
        public virtual string Language { get; set; } = "Auto";
        public virtual string SelectedAvatarFile { get; set; } = "";
        public virtual string FeaturesConfiguredAvatar { get; set; } = "";
        public virtual bool AvatarHasTail { get; set; } = true;
        public virtual bool AvatarHasWings { get; set; } = false;

        // Mutual exclusion with CustomAvatars mod
        public virtual bool AutoToggleCustomAvatars { get; set; } = true;

        // Visibility & Camera2
        public virtual bool VisibleInVR { get; set; } = true;
        public virtual bool VisibleInFirstPerson { get; set; } = true;
        public virtual bool HideHeadInFirstPerson { get; set; } = true;
        public virtual bool ShowInMenu { get; set; } = true;
        public virtual bool ShowMenuMirrorPreview { get; set; } = false;

        // Scale & Calibration (Auto / Manuel - unified 1-button T-Pose!)
        public virtual string CalibrationMode { get; set; } = "Auto";
        public virtual bool AutoHeightScale { get; set; } = true;
        public virtual float CalibratedPlayerHeight { get; set; } = 1.65f;
        public virtual float CalibratedPlayerArmSpan { get; set; } = 1.55f;
        public virtual float ManualScale { get; set; } = 1.0f;
        public virtual float ArmScaleMultiplier { get; set; } = 1.0f;
        public virtual float FloorOffset { get; set; } = 0.0f;
        public virtual float HeadZOffset { get; set; } = -0.04f;
        public virtual float HandForwardOffset { get; set; } = 0.0f;
        public virtual float HandUpOffset { get; set; } = 0.0f;
        public virtual float HandSideOffset { get; set; } = 0.0f;
        public virtual float HandRollOffset { get; set; } = 0.0f;
        public virtual float HandPitchOffset { get; set; } = 0.0f;
        public virtual bool AlignPalmToSaber { get; set; } = true;
        public virtual bool CloseHandsOnSabers { get; set; } = true;
        public virtual float FingerGripStrength { get; set; } = 0.90f;
        public virtual bool EnableDynamicArmStretch { get; set; } = true;
        public virtual bool EnableWalkAnimation { get; set; } = true;

        // Microphone LipSync (mouth moves when talking!)
        public virtual bool EnableLipSync { get; set; } = true;
        public virtual string MicrophoneDevice { get; set; } = "";
        public virtual float LipSyncSensitivity { get; set; } = 4.0f;
        public virtual float LipSyncThreshold { get; set; } = 0.005f;

        // PhysBones (full-body furry secondary motion)
        public virtual bool EnablePhysBones { get; set; } = true;
        public virtual float PhysBoneIntensity { get; set; } = 1.0f;
        public virtual float PhysBoneGravityScale { get; set; } = 1.0f;
        public virtual bool EnableColliders { get; set; } = true;
        public virtual bool EnableTailFloorCollider { get; set; } = true;

        // Tail Position & Repeating Automatic Wag (layered with PhysBones!)
        public virtual float TailPitchOffset { get; set; } = 0.0f;
        public virtual float TailYawOffset { get; set; } = 0.0f;
        public virtual bool EnableTailWag { get; set; } = true;
        public virtual float TailWagSpeed { get; set; } = 1.2f;
        public virtual float TailWagAmplitude { get; set; } = 16.0f;
        public virtual float TailWagVertical { get; set; } = 4.0f;

        // Wings Position & Automatic Flapping (for any VRChat avatar with wings: dragon, angel, demon, fairy, cyber...)
        public virtual float WingFoldOffset { get; set; } = 0.0f;
        public virtual float WingPitchOffset { get; set; } = 0.0f;
        public virtual bool EnableWingFlap { get; set; } = true;
        public virtual float WingFlapSpeed { get; set; } = 0.45f;
        public virtual float WingFlapAmplitude { get; set; } = 14.0f;

        // Visuals & AudioLink (VRCBS/BeatSaberToon runtime tweak + Beat Saber music reactivity)
        public virtual string AvatarQuality { get; set; } = "Haute"; // "Basse", "Moyenne", "Haute", "Ultra"
        public virtual bool EnableAudioLink { get; set; } = true;
        public virtual float AudioLinkIntensity { get; set; } = 1.0f;
        public virtual float AvatarBrightness { get; set; } = 1.0f;
        public virtual float AvatarBloom { get; set; } = 0.0f;
        public virtual bool EnableEyeBlink { get; set; } = true;

        public virtual void Changed() { }
    }
}
