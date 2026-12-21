namespace Axrone.Scene.Rendering.OpenGL;

/// <summary>
/// Executes a planned render pass against the OpenGL backend. Programs, VAOs,
/// textures and state are resolved from the GPU cache; the draw loop performs
/// only cached uniform writes and state-deduplicated GL calls.
/// </summary>
public sealed class SceneGlDrawExecutor
{
    internal const string ModelUniform = "u_Model";
    internal const string ViewUniform = "u_View";
    internal const string ProjectionUniform = "u_Projection";
    internal const string ViewProjectionUniform = "u_ViewProjection";
    internal const string CameraPositionUniform = "u_CameraPosition";
    internal const string ElapsedUniform = "u_Elapsed";
    internal const string ReceiveLightingUniform = "u_ReceiveLighting";
    private const string AlbedoUniform = "u_Albedo";
    private const string MetallicUniform = "u_Metallic";
    private const string RoughnessUniform = "u_Roughness";
    private const string EmissiveUniform = "u_Emissive";
    private const string NormalScaleUniform = "u_NormalScale";
    private const string OcclusionUniform = "u_Occlusion";
    private const string AlphaCutoffUniform = "u_AlphaCutoff";
    private const string TilingUniform = "u_Tiling";
    private const string OffsetUniform = "u_Offset";
    private const string LightDirectionUniform = "u_LightDirection";
    private const string LightColorUniform = "u_LightColor";
    private const string LightIntensityUniform = "u_LightIntensity";
    private const string AmbientLightUniform = "u_AmbientLight";
    private const string DirectionalAmbientColorUniform = "u_DirectionalLightAmbientColor";
    private const string SkyLightUniform = "u_SkyLight";
    private const string GroundLightUniform = "u_GroundLight";
    private const string OutputGammaUniform = "u_OutputGamma";
    private const string EditorPreviewUniform = "u_EditorPreview";
    private const string PointLightPositionUniform = "u_PointLightPosition";
    private const string PointLightColorUniform = "u_PointLightColor";
    private const string PointLightIntensityUniform = "u_PointLightIntensity";
    private const string PointLightRangeUniform = "u_PointLightRange";
    private const string SpotLightPositionUniform = "u_SpotLightPosition";
    private const string SpotLightDirectionUniform = "u_SpotLightDirection";
    private const string SpotLightColorUniform = "u_SpotLightColor";
    private const string SpotLightIntensityUniform = "u_SpotLightIntensity";
    private const string SpotLightRangeUniform = "u_SpotLightRange";
    private const string SpotLightInnerCosUniform = "u_SpotLightInnerCos";
    private const string SpotLightOuterCosUniform = "u_SpotLightOuterCos";
    private const string FogEnabledUniform = "u_FogEnabled";
    private const string FogColorUniform = "u_FogColor";
    private const string FogModeUniform = "u_FogMode";
    private const string FogDensityUniform = "u_FogDensity";
    private const string FogRangeUniform = "u_FogStartEnd";

    internal const string RenderTargetSizeUniform = "_RenderTargetSize";
    internal const string ObjectBoundsCenterUniform = "_ObjectBoundsCenter";
    internal const string ObjectBoundsSizeUniform = "_ObjectBoundsSize";
    internal const string MainLightDirectionUniform = "_MainLightDirection";
    internal const string MainLightColorUniform = "_MainLightColor";

    private static readonly Vec3 DefaultMainLightDirection = new(0f, 1f, 0f);

    private readonly GLContext _context;
    private readonly SceneGlAssetCache _assets;

    /// <summary>Creates a draw executor over a GPU asset cache.</summary>
    public SceneGlDrawExecutor(GLContext context, SceneGlAssetCache assets)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(assets);

        _context = context;
        _assets = assets;
    }

    /// <summary>Fog state bound by the last render call (diagnostics/tests).</summary>
    internal SceneFogState LastFog { get; private set; }

    /// <summary>Output gamma bound by the last render call (diagnostics/tests).</summary>
    internal float LastOutputGamma { get; private set; } = 1f;

    /// <summary>Editor preview flag bound by the last render call (diagnostics/tests).</summary>
    internal bool LastEditorPreview { get; private set; }

    /// <summary>Renders one pass and returns the submitted draw count.</summary>
    public int Render(
        SceneWorld world,
        SceneCameraFrame camera,
        ReadOnlySpan<SceneRenderItem> items,
        LightingSelectionState? lighting,
        SceneRenderPassDefinition pass,
        SceneRenderFrameState frameState,
        float elapsedSeconds = 0.0f,
        in SceneFogState fog = default,
        ISceneAreaLightSource? areaLights = null,
        SceneGlReflectionProbeAtlas? probeAtlas = null,
        ISceneReflectionProbeSource? reflectionProbe = null,
        ISceneGlShadowSource? shadow = null,
        float outputGamma = 1f,
        bool editorPreview = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(pass);
        ArgumentNullException.ThrowIfNull(frameState);

        _context.AssertRenderThread();
        _context.State.SetViewport(0, 0, camera.ViewportWidth, camera.ViewportHeight);
        LastFog = fog;
        LastOutputGamma = outputGamma;
        LastEditorPreview = editorPreview;

        BeginPass(camera, pass);
        ExtractLighting(lighting, out LightingValues lights);

        Mat4 view = camera.ViewMatrix;
        Mat4 projection = camera.ProjectionMatrix;
        Mat4 viewProjection = camera.ViewProjectionMatrix;
        Vec3 cameraPosition = camera.Position;
        Vec2 renderTargetSize = new(Math.Max(1, camera.ViewportWidth), Math.Max(1, camera.ViewportHeight));

        int drawCalls = 0;
        for (int i = 0; i < items.Length; i++)
        {
            ref readonly SceneRenderItem item = ref items[i];

            if (!_assets.TryGetMaterial(item.MaterialId, out SceneGlMaterial? material) ||
                !_assets.TryGetMesh(item.MeshId, out GLMesh? mesh))
            {
                continue;
            }

            SceneMaterialPass? matchedPass = ResolveMaterialPass(material.Definition.Passes, pass.Id);
            if (!IsPassEnabled(matchedPass, material.Definition.Uniforms))
            {
                continue;
            }

            SceneGlShader shader = ResolvePassShader(matchedPass) ?? material.Shader;
            shader.Bind();

            Mat4 model = world.GetWorldMatrix3D(item.Entity);
            shader.SetMatrix4(ModelUniform, in model);
            shader.SetMatrix4(ViewUniform, in view);
            shader.SetMatrix4(ProjectionUniform, in projection);
            shader.SetMatrix4(ViewProjectionUniform, in viewProjection);
            shader.SetVec3(CameraPositionUniform, in cameraPosition);
            shader.SetFloat(ElapsedUniform, elapsedSeconds);
            shader.SetBool(ReceiveLightingUniform, item.ReceiveLighting);

            Aabb3D worldBounds = ResolveWorldBounds(in item, mesh.Bounds, in model);
            ApplyExternalUniforms(shader, in renderTargetSize, in worldBounds, in lights);

            ApplySurface(shader, material.Surface);
            SceneGlMaterialExtensionBinder.Bind(shader, material.Surface);
            ApplyLighting(shader, in lights);
            ApplyFog(shader, in fog);
            shader.SetFloat(OutputGammaUniform, outputGamma);
            shader.SetInt(EditorPreviewUniform, editorPreview ? 1 : 0);
            ApplyCustomUniforms(shader, material.UniformEntries.Span);
            BindTextures(_context, shader, material.TextureSlots.Span);
            SceneGlAreaLightBinder.Bind(shader, areaLights is null ? default : areaLights.AreaLights);
            if (probeAtlas is not null && reflectionProbe is not null &&
                reflectionProbe.TryGetSelectedProbe(out SceneReflectionProbeRenderItem probe))
            {
                SceneGlReflectionProbeBinder.Bind(_context, shader, probeAtlas, in probe);
            }

            if (shadow is not null)
            {
                if (!shadow.TryBind(_context, shader))
                {
                    shadow.BindFogOnly(shader);
                }
            }

            ApplyState(_context, item.Transparent, material, pass);

            int triangles = mesh.Topology == GLConst.Triangles
                ? (mesh.IndexCount > 0 ? mesh.IndexCount / 3 : mesh.VertexCount / 3)
                : 0;

            mesh.Draw();
            frameState.RecordDraw(triangles);
            drawCalls++;
        }

        _context.State.BindVertexArray(0);
        _context.State.UseProgram(0);
        return drawCalls;
    }

    private void BeginPass(SceneCameraFrame camera, SceneRenderPassDefinition pass)
    {
        // The camera's authored clear flags restrict what the active pass may
        // clear (SceneCamera.ClearMask); the pass only decides whether it owns
        // the clear at all.
        SceneClearMask clearMask = pass.ClearMask & camera.Camera.ClearMask;

        if ((clearMask & SceneClearMask.Color) != 0)
        {
            Vec4 color = pass.ClearColor ?? camera.Camera.ClearColor;
            _context.State.SetColorMask(true, true, true, true);
            _context.State.SetClearColor(color.X, color.Y, color.Z, color.W);
            _context.GL.Clear(GLConst.ColorBufferBit);
        }

        if ((clearMask & SceneClearMask.Depth) != 0)
        {
            float depth = pass.ClearDepth ?? camera.Camera.ClearDepth;
            _context.State.SetDepthMask(true);
            _context.State.SetClearDepth(depth);
            _context.GL.Clear(GLConst.DepthBufferBit);
        }
    }

    /// <summary>
    /// Resolves the world-space AABB that feeds the <c>_ObjectBounds*</c> uniforms.
    /// Mesh bounds win because they carry per-axis extents; the render item's bounding
    /// sphere is only a fallback for meshes that publish no box. An item with neither
    /// reports a unit box at the origin so shaders that divide by size never see zero.
    /// </summary>
    internal static Aabb3D ResolveWorldBounds(in SceneRenderItem item, in Aabb3D meshBounds, in Mat4 model)
    {
        Vec3 localSize = meshBounds.Size;
        if (localSize.X > 0f || localSize.Y > 0f || localSize.Z > 0f)
        {
            return meshBounds.Transform(in model);
        }

        if (item.HasBounds)
        {
            return Aabb3D.FromSphere(item.WorldBounds).Transform(in model);
        }

        return Aabb3D.FromCenterExtents(Vec3.Zero, new Vec3(0.5f, 0.5f, 0.5f));
    }

    /// <summary>
    /// Binds the engine-owned ("external") uniforms a contract shader may reference but never
    /// author: render target size, world object bounds, and the main directional light.
    /// Every write is location-guarded by <see cref="SceneGlShader"/>, so a program that
    /// optimizes a uniform away simply ignores the call.
    /// </summary>
    internal static void ApplyExternalUniforms(
        SceneGlShader shader,
        in Vec2 renderTargetSize,
        in Aabb3D worldBounds,
        in LightingValues lights)
    {
        ArgumentNullException.ThrowIfNull(shader);

        shader.SetVec2(RenderTargetSizeUniform, in renderTargetSize);

        Vec3 boundsCenter = worldBounds.Center;
        Vec3 boundsSize = worldBounds.Size;
        shader.SetVec3(ObjectBoundsCenterUniform, in boundsCenter);
        shader.SetVec3(ObjectBoundsSizeUniform, in boundsSize);

        Vec3 mainLightDirection = ResolveMainLightDirection(lights.DirectionalDirection);
        Vec3 mainLightColor = lights.DirectionalColor;
        shader.SetVec3(MainLightDirectionUniform, in mainLightDirection);
        shader.SetVec3(MainLightColorUniform, in mainLightColor);
    }

    /// <summary>
    /// Returns a unit-length main light direction, falling back to +Y when the scene has no
    /// directional light. Mirrors the <c>length(u_LightDirection) &gt; 1e-5</c> guard the built-in
    /// shader bodies apply, so a zero-length light never reaches <c>normalize()</c> in GLSL.
    /// </summary>
    internal static Vec3 ResolveMainLightDirection(Vec3 direction)
    {
        float length = direction.Length();
        return length > 1e-5f ? direction / length : DefaultMainLightDirection;
    }

    internal static void ApplyFog(SceneGlShader shader, in SceneFogState fog)
    {
        shader.SetInt(FogEnabledUniform, fog.Enabled ? 1 : 0);

        if (!fog.Enabled)
        {
            return;
        }

        Vec3 color = fog.Color;
        shader.SetVec3(FogColorUniform, in color);
        shader.SetInt(FogModeUniform, (int)fog.Mode);
        shader.SetFloat(FogDensityUniform, fog.Density);

        var range = new Vec2(fog.RangeStart, fog.RangeEnd);
        shader.SetVec2(FogRangeUniform, in range);
    }

    internal static void ApplySurface(SceneGlShader shader, SceneMaterialSurface surface)
    {
        Vec4 albedo = surface.Albedo;
        Vec3 emissive = surface.Emissive;
        Vec2 tiling = surface.Tiling;
        Vec2 offset = surface.Offset;

        shader.SetVec4(AlbedoUniform, in albedo);
        shader.SetFloat(MetallicUniform, surface.Metallic);
        shader.SetFloat(RoughnessUniform, surface.Roughness);
        shader.SetFloat(NormalScaleUniform, surface.NormalScale);
        shader.SetFloat(OcclusionUniform, surface.Occlusion);
        shader.SetFloat(AlphaCutoffUniform, surface.AlphaCutoff);
        shader.SetVec3(EmissiveUniform, in emissive);
        shader.SetVec2(TilingUniform, in tiling);
        shader.SetVec2(OffsetUniform, in offset);
        shader.SetFloat("_OcclusionFactor", surface.Occlusion);
        shader.SetFloat("_EmissiveIntensity", surface.EmissiveIntensity);
        shader.SetFloat("_OpacityFactor", 1.0f);
        shader.SetInt("_OpacityTexture_TexCoord", -1);
    }

    internal static void ApplyLighting(SceneGlShader shader, in LightingValues lights)
    {
        shader.SetVec3(LightDirectionUniform, in lights.DirectionalDirection);
        shader.SetVec3(LightColorUniform, in lights.DirectionalColor);
        shader.SetFloat(LightIntensityUniform, lights.DirectionalIntensity);
        shader.SetVec3(AmbientLightUniform, in lights.Ambient);
        shader.SetVec3(DirectionalAmbientColorUniform, in lights.DirectionalAmbient);
        shader.SetVec3(SkyLightUniform, in lights.Sky);
        shader.SetVec3(GroundLightUniform, in lights.Ground);

        shader.SetVec3(PointLightPositionUniform, in lights.PointPosition);
        shader.SetVec3(PointLightColorUniform, in lights.PointColor);
        shader.SetFloat(PointLightIntensityUniform, lights.PointIntensity);
        shader.SetFloat(PointLightRangeUniform, lights.PointRange);

        shader.SetVec3(SpotLightPositionUniform, in lights.SpotPosition);
        shader.SetVec3(SpotLightDirectionUniform, in lights.SpotDirection);
        shader.SetVec3(SpotLightColorUniform, in lights.SpotColor);
        shader.SetFloat(SpotLightIntensityUniform, lights.SpotIntensity);
        shader.SetFloat(SpotLightRangeUniform, lights.SpotRange);
        shader.SetFloat(SpotLightInnerCosUniform, lights.SpotInnerCos);
        shader.SetFloat(SpotLightOuterCosUniform, lights.SpotOuterCos);
    }

    internal static void ApplyCustomUniforms(SceneGlShader shader, ReadOnlySpan<SceneGlUniformEntry> uniforms)
    {
        for (int i = 0; i < uniforms.Length; i++)
        {
            ref readonly SceneGlUniformEntry entry = ref uniforms[i];
            SceneUniformValue value = entry.Value;

            switch (value.Kind)
            {
                case SceneUniformKind.Float:
                    shader.SetFloat(entry.Name, value.X);
                    break;
                case SceneUniformKind.Int:
                    shader.SetInt(entry.Name, value.I);
                    break;
                case SceneUniformKind.UInt:
                    shader.SetUInt(entry.Name, value.U);
                    break;
                case SceneUniformKind.Bool:
                    shader.SetBool(entry.Name, value.B);
                    break;
                case SceneUniformKind.Vec2:
                    {
                        Vec2 vector = new(value.X, value.Y);
                        shader.SetVec2(entry.Name, in vector);
                        break;
                    }
                case SceneUniformKind.Vec3:
                    {
                        Vec3 vector = new(value.X, value.Y, value.Z);
                        shader.SetVec3(entry.Name, in vector);
                        break;
                    }
                case SceneUniformKind.Vec4:
                    {
                        Vec4 vector = new(value.X, value.Y, value.Z, value.W);
                        shader.SetVec4(entry.Name, in vector);
                        break;
                    }
                default:
                    break;
            }
        }
    }

    internal static void BindTextures(GLContext context, SceneGlShader shader, ReadOnlySpan<SceneGlTextureSlot> slots)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            ref readonly SceneGlTextureSlot slot = ref slots[i];
            uint unit = (uint)slot.Unit;
            context.State.BindTexture2D(unit, slot.Texture.Id);
            context.State.BindSampler(unit, slot.Sampler.Id);
            shader.SetInt(slot.UniformName, slot.Unit);
        }
    }

    internal static void ApplyState(
        GLContext context,
        bool transparent,
        SceneGlMaterial material,
        SceneRenderPassDefinition pass)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(pass);

        SceneMaterialPass? materialPass = ResolveMaterialPass(material.Definition.Passes, pass.Id) ?? material.PrimaryPass;
        SceneGlShaderState authored = material.ShaderState;

        bool depthTest = materialPass?.DepthTest ?? pass.DepthTest ?? authored.DepthTest;
        bool depthWrite = materialPass?.DepthWrite ?? !transparent;
        bool cull = materialPass?.Cull ?? pass.Cull ?? authored.CullEnabled;
        context.State.SetDepthTest(depthTest);
        context.State.SetDepthMask(depthWrite);
        context.State.SetCullFace(cull);
        SceneGlCullMode cullMode = materialPass?.CullMode switch
        {
            "front" => SceneGlCullMode.Front,
            "back" => SceneGlCullMode.Back,
            _ => authored.Cull
        };
        context.State.SetCullMode(MapCullMode(cull ? cullMode : SceneGlCullMode.Back));
        SceneGlBlendMapping mapping = SceneGlBlendStateMapper.Resolve(material, pass, transparent, materialPass);
        context.State.SetBlend(mapping.Enabled);

        if (mapping.Enabled)
        {
            context.State.SetBlendFuncSeparate(
                mapping.SourceColor,
                mapping.DestinationColor,
                mapping.SourceAlpha,
                mapping.DestinationAlpha);
            context.State.SetBlendEquationSeparate(mapping.ColorEquation, mapping.AlphaEquation);
        }
    }

    private SceneGlShader? ResolvePassShader(SceneMaterialPass? materialPass)
    {
        if (materialPass?.ShaderId is { Length: > 0 } shaderName &&
            _assets.TryGetShader(SceneAssetId<ShaderAssetTag>.FromName(shaderName), out SceneGlShader? passShader))
        {
            return passShader;
        }

        return null;
    }

    private static SceneMaterialPass? ResolveMaterialPass(
        IReadOnlyList<SceneMaterialPass> passes,
        SceneAssetId<RenderPassAssetTag> passId)
    {
        if (!passId.Value.IsValid)
        {
            return null;
        }

        for (int i = 0; i < passes.Count; i++)
        {
            SceneMaterialPass candidate = passes[i];
            if (NamesSymbol(candidate.Id, passId) || NamesSymbol(candidate.Phase, passId))
            {
                return candidate;
            }
        }

        return null;
    }

    // Render-pass identity is a hashed symbol, so the authored pass id or phase has
    // to be hashed to meet it; comparing against ToString() would read the digest.
    private static bool NamesSymbol(string? candidateName, SceneAssetId<RenderPassAssetTag> passId) =>
        !string.IsNullOrEmpty(candidateName) && SceneStringId.FromName(candidateName) == passId.Value;

    private static bool IsPassEnabled(
        SceneMaterialPass? materialPass,
        IReadOnlyDictionary<string, SceneUniformValue> uniforms)
    {
        if (materialPass?.EnabledWhenUniformNonZero is not { Length: > 0 } uniformName)
        {
            return true;
        }

        if (!uniforms.TryGetValue(uniformName, out SceneUniformValue value))
        {
            return false;
        }

        return value.Kind switch
        {
            SceneUniformKind.Float => MathF.Abs(value.X) > 0.0001f,
            SceneUniformKind.Int => value.I != 0,
            SceneUniformKind.Bool => value.B,
            _ => true
        };
    }

    private static uint MapCullMode(SceneGlCullMode mode) => mode switch
    {
        SceneGlCullMode.Front => GLConst.Front,
        _ => GLConst.Back
    };

    internal static void ExtractLighting(
        LightingSelectionState? lighting,
        out LightingValues values)
    {
        values = default;
        if (lighting is null)
        {
            return;
        }

        LightingStats stats = lighting.Stats;
        values.Ambient = lighting.Environment.Ambient;
        values.Sky = lighting.Environment.Sky;
        values.Ground = lighting.Environment.Ground;

        if (stats.SelectedDirectionalCount > 0)
        {
            ReadOnlySpan<float> directions = lighting.DirectionalDirections.Span;
            ReadOnlySpan<float> colors = lighting.DirectionalColors.Span;
            ReadOnlySpan<float> intensities = lighting.DirectionalIntensities.Span;
            ReadOnlySpan<float> ambientColors = lighting.DirectionalAmbientColors.Span;

            values.DirectionalDirection = new Vec3(directions[0], directions[1], directions[2]);
            values.DirectionalColor = new Vec3(colors[0], colors[1], colors[2]);
            values.DirectionalAmbient = new Vec3(ambientColors[0], ambientColors[1], ambientColors[2]);
            values.DirectionalIntensity = intensities[0];
        }

        if (stats.SelectedPointCount > 0)
        {
            ReadOnlySpan<float> positions = lighting.PointPositions.Span;
            ReadOnlySpan<float> colors = lighting.PointColors.Span;
            ReadOnlySpan<float> intensities = lighting.PointIntensities.Span;
            ReadOnlySpan<float> ranges = lighting.PointRanges.Span;

            values.PointPosition = new Vec3(positions[0], positions[1], positions[2]);
            values.PointColor = new Vec3(colors[0], colors[1], colors[2]);
            values.PointIntensity = intensities[0];
            values.PointRange = ranges[0];
        }

        if (stats.SelectedSpotCount > 0)
        {
            ReadOnlySpan<float> positions = lighting.SpotPositions.Span;
            ReadOnlySpan<float> directions = lighting.SpotDirections.Span;
            ReadOnlySpan<float> colors = lighting.SpotColors.Span;
            ReadOnlySpan<float> intensities = lighting.SpotIntensities.Span;
            ReadOnlySpan<float> ranges = lighting.SpotRanges.Span;
            ReadOnlySpan<float> inner = lighting.SpotInnerConeCosines.Span;
            ReadOnlySpan<float> outer = lighting.SpotOuterConeCosines.Span;

            values.SpotPosition = new Vec3(positions[0], positions[1], positions[2]);
            values.SpotDirection = new Vec3(directions[0], directions[1], directions[2]);
            values.SpotColor = new Vec3(colors[0], colors[1], colors[2]);
            values.SpotIntensity = intensities[0];
            values.SpotRange = ranges[0];
            values.SpotInnerCos = inner[0];
            values.SpotOuterCos = outer[0];
        }
    }

    internal struct LightingValues
    {
        public Vec3 Ambient;
        public Vec3 Sky;
        public Vec3 Ground;
        public Vec3 DirectionalDirection;
        public Vec3 DirectionalColor;
        public Vec3 DirectionalAmbient;
        public float DirectionalIntensity;
        public Vec3 PointPosition;
        public Vec3 PointColor;
        public float PointIntensity;
        public float PointRange;
        public Vec3 SpotPosition;
        public Vec3 SpotDirection;
        public Vec3 SpotColor;
        public float SpotIntensity;
        public float SpotRange;
        public float SpotInnerCos;
        public float SpotOuterCos;
    }
}
