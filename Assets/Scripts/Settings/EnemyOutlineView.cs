using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Combat.Enemies;

// Draws a line around every living enemy in view, from the Enemy outline setting. Costs nothing while it is off.
public static class EnemyOutlineView
{
    private const string ShaderPath = "Shaders/EnemyOutline";
    // Line width in pixels on a screen 1080 pixels high
    private const float Width = 2f;

    private static Material material;
    private static OutlinePass pass;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        GameSettings.EnemyOutline.Changed -= Show;
        GameSettings.EnemyOutline.Changed += Show;
        Show();
    }

    private static void Show()
    {
        RenderPipelineManager.beginCameraRendering -= AddTo;
        var choice = GameSettings.EnemyOutline.Value;
        if (choice == GameSettings.EnemyOutlineChoice.Off || !Application.isPlaying) return;
        if (material == null)
        {
            var shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null) { Debug.LogError("[Settings] The enemy outline shader is missing."); return; }
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            pass = new OutlinePass(material);
        }
        material.SetColor(OutlinePass.ColorId, ColorOf(choice));
        RenderPipelineManager.beginCameraRendering += AddTo;
    }

    private static Color ColorOf(GameSettings.EnemyOutlineChoice choice)
    {
        switch (choice)
        {
            case GameSettings.EnemyOutlineChoice.Red: return new Color(1f, 0.15f, 0.1f);
            case GameSettings.EnemyOutlineChoice.Yellow: return new Color(1f, 0.9f, 0.1f);
            case GameSettings.EnemyOutlineChoice.Cyan: return new Color(0.1f, 0.9f, 1f);
            default: return Color.white;
        }
    }

    // Only the player's own view, not the weapon's camera or one that draws into a texture.
    private static void AddTo(ScriptableRenderContext context, Camera camera)
    {
        if (!Application.isPlaying || material == null || camera.cameraType != CameraType.Game || camera.targetTexture != null) return;
        if (!camera.TryGetComponent(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Base) return;
        if (EnemyDefinitionApplier.Active.Count > 0) data.scriptableRenderer.EnqueuePass(pass);
    }

    private sealed class OutlinePass : ScriptableRenderPass
    {
        public static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int StepId = Shader.PropertyToID("_OutlineStep");
        private const int MaskPass = 0, LinePass = 1;

        private readonly Material material;

        private sealed class MaskData { public Material Material; }

        private sealed class LineData
        {
            public Material Material;
            public TextureHandle Mask;
        }

        public OutlinePass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var targets = frame.Get<UniversalResourceData>();
            if (targets.isActiveTargetBackBuffer) return;

            // As many samples as the camera's depth, which it is drawn against
            var size = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            size.graphicsFormat = GraphicsFormat.R8_UNorm;
            size.depthStencilFormat = GraphicsFormat.None;
            var mask = UniversalRenderer.CreateRenderGraphTexture(graph, size, "_EnemyOutlineMask", true, FilterMode.Bilinear);
            float width = Mathf.Max(1f, Width * size.height / 1080f);
            material.SetVector(StepId, new Vector4(width / size.width, width / size.height, 0f, 0f));

            using (var builder = graph.AddRasterRenderPass<MaskData>("Enemy Outline Mask", out var data))
            {
                data.Material = material;
                builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(targets.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc((MaskData d, RasterGraphContext c) => DrawEnemies(c.cmd, d.Material));
            }

            using (var builder = graph.AddRasterRenderPass<LineData>("Enemy Outline", out var data))
            {
                data.Material = material;
                data.Mask = mask;
                builder.UseTexture(mask, AccessFlags.Read);
                builder.SetRenderAttachment(targets.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc((LineData d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.Mask, new Vector4(1f, 1f, 0f, 0f), d.Material, LinePass));
            }
        }

        private static void DrawEnemies(RasterCommandBuffer cmd, Material material)
        {
            foreach (var enemy in EnemyDefinitionApplier.Active)
            {
                if (enemy == null || enemy.Health == null || enemy.Health.CurrentHealth <= 0f) continue;
                var body = enemy.Body;
                for (int i = 0; i < body.Count; i++)
                {
                    var part = body[i];
                    if (part == null || !part.enabled || !part.isVisible) continue;
                    int count = SubMeshes(part);
                    for (int s = 0; s < count; s++) cmd.DrawRenderer(part, material, s, MaskPass);
                }
            }
        }

        private static int SubMeshes(Renderer part)
        {
            Mesh mesh = null;
            if (part is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            else if (part.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
            return mesh != null ? mesh.subMeshCount : 0;
        }
    }
}
