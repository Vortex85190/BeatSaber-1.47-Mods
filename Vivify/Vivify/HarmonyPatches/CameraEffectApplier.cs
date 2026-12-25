using System;
using System.Collections.Generic;
using System.Linq;
using CustomJSONData.CustomBeatmap;
using Heck.ReLoad;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Rendering;
using Vivify.PostProcessing;
using Zenject;

namespace Vivify.HarmonyPatches;

internal class CameraEffectApplier : IInitializable, IDisposable
{
    private readonly Dictionary<Camera, PostProcessingController> _postProcessingControllers = new();

    private readonly ReLoader? _reLoader;
    private readonly int _prewarmCount;

    [UsedImplicitly]
    private CameraEffectApplier(
        IReadonlyBeatmapData beatmapData,
        [InjectOptional] ReLoader? reLoader)
    {
        _reLoader = reLoader;
        if (reLoader != null)
        {
            reLoader.Rewinded += OnRewind;
        }

        // TODO: correctly count concurrent created cameras
        _prewarmCount = ((CustomBeatmapData)beatmapData).customEventDatas.Any(
            n => n.eventType == VivifyController.DECLARE_CULLING_TEXTURE)
            ? 1
            : 0;

        foreach (PostProcessingOrder key in Enum.GetValues(typeof(PostProcessingOrder)))
        {
            if (!Effects.ContainsKey(key))
            {
                Effects[key] = [];
            }
        }
    }

    internal Dictionary<string, CreateCameraData> CameraDatas { get; } = new();

    internal Dictionary<string, CreateScreenTextureData> DeclaredTextureDatas { get; } = new();

    internal Dictionary<PostProcessingOrder, List<MaterialData>> Effects { get; } = new();

    public void Initialize()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    public void Dispose()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        _postProcessingControllers.Clear();
        Reset();

        if (_reLoader != null)
        {
            _reLoader.Rewinded -= OnRewind;
        }
    }

    private void OnRewind()
    {
        Reset();
    }

    private void Reset()
    {
        CameraDatas.Clear();
        DeclaredTextureDatas.Clear();

        foreach (List<MaterialData>? materials in Effects.Values)
        {
            materials.Clear();
        }
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || _postProcessingControllers.ContainsKey(camera))
        {
            return;
        }

        PostProcessingController? postProcessingController = camera.GetComponent<PostProcessingController?>();
        if (postProcessingController == null)
        {
            return;
        }

        _postProcessingControllers[camera] = postProcessingController;
        postProcessingController.CameraDatas = CameraDatas;
        postProcessingController.DeclaredTextureDatas = DeclaredTextureDatas;
        postProcessingController.Effects = Effects;
        postProcessingController.PrewarmCameras(_prewarmCount);
    }
}
