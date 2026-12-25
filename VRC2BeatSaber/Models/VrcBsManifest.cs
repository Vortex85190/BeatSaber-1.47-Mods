using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRC2BeatSaber.Models
{
    [Serializable]
    public class VrcBsAvatarManifest
    {
        public int formatVersion = 1;
        public string avatarName = "Avatar";
        public string author = "";
        public string exporterVersion = "1.0.0";
        public string targetBeatSaberVersion = "1.40.8";
        public string unityVersion = "";
        public string prefabAssetName = "AvatarRoot";

        public float avatarHeight = 1.65f;
        public float eyeHeight = 1.55f;
        public float armSpan = 1.55f;
        public bool isDigitigrade = false;

        public Vec3Data viewPosition = new Vec3Data(0f, 1.55f, 0.08f);
        public Vec3Data leftHandOffset = new Vec3Data();
        public Vec3Data rightHandOffset = new Vec3Data();
        public Vec3Data leftHandRotationEuler = new Vec3Data();
        public Vec3Data rightHandRotationEuler = new Vec3Data();

        public VrcBsHumanoidBoneMap bones = new VrcBsHumanoidBoneMap();
        public List<string> firstPersonHiddenBonePaths = new List<string>();
        public List<string> firstPersonHiddenRendererPaths = new List<string>();

        public string blinkRendererPath = "";
        public List<string> blinkBlendShapeNames = new List<string>();

        public string lipSyncRendererPath = "";
        public VrcBsVisemeMap visemes = new VrcBsVisemeMap();

        public List<VrcBsPhysBoneData> physBones = new List<VrcBsPhysBoneData>();
        public List<VrcBsColliderData> colliders = new List<VrcBsColliderData>();
    }

    [Serializable]
    public struct Vec3Data
    {
        public float x;
        public float y;
        public float z;

        public Vec3Data(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public Vector3 ToVector3() => new Vector3(x, y, z);
    }

    [Serializable]
    public class VrcBsHumanoidBoneMap
    {
        public string hips = "";
        public string spine = "";
        public string chest = "";
        public string upperChest = "";
        public string neck = "";
        public string head = "";
        public string leftEye = "";
        public string rightEye = "";
        public string jaw = "";

        public string leftShoulder = "";
        public string leftUpperArm = "";
        public string leftLowerArm = "";
        public string leftHand = "";

        public string rightShoulder = "";
        public string rightUpperArm = "";
        public string rightLowerArm = "";
        public string rightHand = "";

        public string leftUpperLeg = "";
        public string leftLowerLeg = "";
        public string leftFoot = "";
        public string leftToes = "";

        public string rightUpperLeg = "";
        public string rightLowerLeg = "";
        public string rightFoot = "";
        public string rightToes = "";
    }

    [Serializable]
    public class VrcBsVisemeMap
    {
        public string aa = "";
        public string oh = "";
        public string ou = "";
        public string ih = "";
        public string ee = "";
        public string ch = "";
        public string ss = "";
    }

    [Serializable]
    public struct VrcBsCurveKey
    {
        public float time;
        public float value;

        public VrcBsCurveKey(float time, float value)
        {
            this.time = time;
            this.value = value;
        }
    }

    [Serializable]
    public class VrcBsPhysBoneData
    {
        public string name = "";
        public string source = "VRCPhysBone";
        public string rootTransformPath = "";
        public List<string> ignoreTransformPaths = new List<string>();
        public bool ignoreOtherPhysBones = true;
        public Vec3Data endpointPosition = new Vec3Data();
        public int multiChildType = 0;

        public int integrationType = 0;
        public float pull = 0.2f;
        public float spring = 0.2f;
        public float stiffness = 0.2f;
        public float gravity = 0.0f;
        public float gravityFalloff = 0.0f;
        public int immobileType = 0;
        public float immobile = 0.0f;

        public bool allowCollision = true;
        public float radius = 0.03f;
        public List<int> colliderIndices = new List<int>();

        public int limitType = 0;
        public float maxAngleX = 45f;
        public float maxAngleZ = 45f;
        public Vec3Data limitRotation = new Vec3Data();

        public List<VrcBsCurveKey> pullCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> springCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> stiffnessCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> gravityCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> gravityFalloffCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> immobileCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> radiusCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> maxAngleXCurve = new List<VrcBsCurveKey>();
        public List<VrcBsCurveKey> maxAngleZCurve = new List<VrcBsCurveKey>();
    }

    [Serializable]
    public class VrcBsColliderData
    {
        public string name = "";
        public string rootTransformPath = "";
        public int shapeType = 0; // 0=Sphere, 1=Capsule, 2=Plane
        public float radius = 0.1f;
        public float height = 0.0f;
        public Vec3Data position = new Vec3Data();
        public Vec3Data rotationEuler = new Vec3Data();
        public bool insideBounds = false;
    }
}
