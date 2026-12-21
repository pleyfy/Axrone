namespace Axrone.Scene.Assets;

using System.Collections.Frozen;

/// <summary>Render domain targeted by a Material Contract definition.</summary>
public enum MaterialDomainId : byte
{
    Surface = 0,
    Decal = 1,
    PostProcess = 2,
    Volume = 3
}

/// <summary>Canonical Material Contract model families.</summary>
public enum MaterialModelId : byte
{
    Pbr = 0,
    Unlit = 1,
    Toon = 2,
    Hair = 3,
    Cloth = 4,
    Water = 5,
    Foliage = 6,
    Sprite = 7,
    Particle = 8,
    Composable = 9,
    Decal = 10,
    PostProcess = 11,
    Volume = 12
}

/// <summary>Target profile governed by Material Contract capability checks.</summary>
public enum MaterialRenderProfileId : byte
{
    WebGl2Standard = 0,
    WebGl2Minimal = 1,
    Native = 2
}

/// <summary>Truthful capability state for a domain, model, or Output Slot.</summary>
public enum MaterialCapabilityStatus : byte
{
    Supported = 0,
    Partial = 1,
    Unsupported = 2
}

/// <summary>Shader stage targeted by an Output Slot.</summary>
public enum MaterialStageId : byte
{
    Vertex = 0,
    Fragment = 1
}

/// <summary>Material Contract Output Slot specification on Material Root.</summary>
public sealed record MaterialOutputSlot(
    string Key,
    string Label,
    MaterialStageId Stage,
    string Section,
    string ValueType,
    string Semantic,
    string? BindingKey = null,
    string? DefaultValue = null,
    bool Optional = false,
    bool Advanced = false,
    MaterialCapabilityStatus Capability = MaterialCapabilityStatus.Supported);

/// <summary>Material Contract pass plan entry.</summary>
public sealed record MaterialPassPlanEntry(
    string Id,
    string Phase,
    string? ShaderId = null,
    bool Required = false,
    string? CullMode = null,
    bool? DepthWrite = null,
    bool? DepthTest = null,
    bool? Blend = null,
    string? EnabledWhenUniformNonZero = null);

/// <summary>Capability verdict across all three Render Profiles.</summary>
public sealed record MaterialProfileCapabilities(
    MaterialCapabilityStatus WebGl2Standard,
    MaterialCapabilityStatus WebGl2Minimal,
    MaterialCapabilityStatus Native,
    string Notes);

/// <summary>Single-source native definition of one Material Contract model.</summary>
public sealed record MaterialModelDefinition(
    MaterialModelId ModelId,
    string Id,
    string Label,
    MaterialDomainId Domain,
    SceneMaterialShadingModel ShadingModel,
    string DefaultShaderId,
    string DefaultTemplateId,
    IReadOnlyList<MaterialOutputSlot> OutputSlots,
    IReadOnlyList<MaterialPassPlanEntry> PassPlan,
    MaterialProfileCapabilities Capabilities);

/// <summary>
/// AOT-safe single-source definition of one Material Contract render domain.
/// Carries the domain-level offset execution capability so callers never have to
/// probe the model slot tables to learn whether a domain can offset at all.
/// </summary>
public sealed record MaterialDomainDefinition(
    MaterialDomainId DomainId,
    string Id,
    string Label,
    string Description,
    MaterialModelId? DefaultModelId,
    bool SupportsVertexOffset,
    bool SupportsDepthOffset,
    MaterialProfileCapabilities Capabilities);

/// <summary>
/// AOT-safe single-source Material Contract registry mirroring
/// <c>@axrone/render-core/material-contract</c> across native C# engine packages and Native Editor.
/// </summary>
public static class MaterialContract
{
    /// <summary>Schema/contract version identifier.</summary>
    public const int ContractVersion = 2;

    private static readonly IReadOnlyList<MaterialOutputSlot> StandardPbrSlots = BuildPbrSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> UnlitSlots = BuildUnlitSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> ToonSlots = BuildToonSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> HairSlots = BuildHairSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> ClothSlots = BuildClothSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> WaterSlots = BuildWaterSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> FoliageSlots = BuildFoliageSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> SpriteSlots = BuildSpriteSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> ParticleSlots = BuildParticleSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> ComposableSlots = BuildComposableSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> DecalSlots = BuildDecalSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> PostProcessSlots = BuildPostProcessSlots();
    private static readonly IReadOnlyList<MaterialOutputSlot> VolumeSlots = BuildVolumeSlots();

    private static readonly MaterialPassPlanEntry[] StandardSurfacePassPlan =
    [
        new("main", "default", Required: true),
        new("forward-add", "forward-add"),
        new("shadow-caster", "shadow-caster"),
    ];

    private static readonly MaterialPassPlanEntry[] PbrSurfacePassPlan =
    [
        .. StandardSurfacePassPlan,
        new(
            "refraction-copy",
            "refraction",
            "post-process/contract",
            DepthTest: false,
            DepthWrite: false,
            EnabledWhenUniformNonZero: "_TransmissionFactor"),
        new(
            "sss-blur",
            "subsurface",
            "post-process/contract",
            DepthTest: false,
            DepthWrite: false,
            Blend: true,
            EnabledWhenUniformNonZero: "_SubsurfaceFactor"),
    ];

    private static readonly MaterialModelDefinition[] ModelList =
    [
        new(
            MaterialModelId.Pbr,
            "pbr",
            "PBR",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Pbr,
            "gltf/pbr",
            "pbr-standard",
            StandardPbrSlots,
            PbrSurfacePassPlan,
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Surface, AO, opacity map, and specular lobes supported on WebGL2 Standard and Native.")),
        new(
            MaterialModelId.Unlit,
            "unlit",
            "Unlit",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Unlit,
            "gltf/unlit",
            "unlit-emissive-fx",
            UnlitSlots,
            [new("main", "default", Required: true), new("shadow-caster", "shadow-caster")],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Supported,
                "Unlit base color, opacity/mask, and emissive outputs supported across all profiles.")),
        new(
            MaterialModelId.Toon,
            "toon",
            "Toon",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Toon,
            "gltf/toon",
            "toon-character",
            ToonSlots,
            [
                new("main", "default", "gltf/toon", Required: true),
                new("outline", "outline", "gltf/toon-outline", CullMode: "front", DepthWrite: true, EnabledWhenUniformNonZero: "_OutlineWidth"),
                new("shadow-caster", "shadow-caster"),
            ],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Stepped toon lighting plus front-culled inverted-hull outline pass.")),
        new(
            MaterialModelId.Hair,
            "hair",
            "Hair",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Hair,
            "gltf/hair",
            "hair-anisotropic",
            HairSlots,
            StandardSurfacePassPlan,
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Dual anisotropic Kajiya-Kay highlight and shift bands.")),
        new(
            MaterialModelId.Cloth,
            "cloth",
            "Cloth",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Cloth,
            "gltf/cloth",
            "cloth-velvet",
            ClothSlots,
            StandardSurfacePassPlan,
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Microfiber sheen fuzz lobe and subsurface wrap diffuse.")),
        new(
            MaterialModelId.Water,
            "water",
            "Water",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Water,
            "gltf/water",
            "water-stylized-ocean",
            WaterSlots,
            [new("main", "default", Required: true), new("forward-add", "forward-add")],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Fresnel water tint, dual-scroll ripple normal perturbation, and Gerstner vertex swell.")),
        new(
            MaterialModelId.Foliage,
            "foliage",
            "Foliage",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Foliage,
            "gltf/foliage",
            "foliage-wind-canopy",
            FoliageSlots,
            StandardSurfacePassPlan,
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Backlit subsurface leaf translucency, cutout opacity map, and wind sway.")),
        new(
            MaterialModelId.Sprite,
            "sprite",
            "Sprite",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Sprite,
            "Render2D/Sprite",
            "sprite-lit-fx",
            SpriteSlots,
            [new("main", "default", "Render2D/Sprite", Required: true)],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Supported,
                "2D sprite tint, alpha cutoff, and glow rim.")),
        new(
            MaterialModelId.Particle,
            "particle",
            "Particle",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Particle,
            "gltf/particle",
            "particle-soft-additive",
            ParticleSlots,
            [new("main", "default", "gltf/particle", Required: true, DepthWrite: false)],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Supported,
                "Soft particle depth fade, Fresnel edge fade, and emissive glow.")),
        new(
            MaterialModelId.Composable,
            "composable",
            "Composable Surface",
            MaterialDomainId.Surface,
            SceneMaterialShadingModel.Composable,
            "gltf/pbr",
            "composable-layered-metal",
            ComposableSlots,
            PbrSurfacePassPlan,
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Modular Surface Attributes bundle lowered cleanly into PBR bindings.")),
        new(
            MaterialModelId.Decal,
            "decal",
            "Decal",
            MaterialDomainId.Decal,
            SceneMaterialShadingModel.Decal,
            "gltf/decal",
            "decal-weathering",
            DecalSlots,
            [new("main", "default", "gltf/decal", Required: true, DepthWrite: false)],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Unsupported, MaterialCapabilityStatus.Supported,
                "Surface overlay decal blend with depth bias and fade factor.")),
        new(
            MaterialModelId.PostProcess,
            "post-process",
            "Post Process",
            MaterialDomainId.PostProcess,
            SceneMaterialShadingModel.PostProcess,
            "post-process/contract",
            "post-process-vignette-grade",
            PostProcessSlots,
            [new("main", "default", "post-process/contract", Required: true, CullMode: "none", DepthWrite: false)],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Partial, MaterialCapabilityStatus.Supported,
                "Screen-space tint, vignette, saturation, and contrast grading.")),
        new(
            MaterialModelId.Volume,
            "volume",
            "Volume",
            MaterialDomainId.Volume,
            SceneMaterialShadingModel.Volume,
            "gltf/volume",
            "volume-fog-cloud",
            VolumeSlots,
            [
                new(
                    "volume-raymarch",
                    "volume",
                    "gltf/volume",
                    Required: true,
                    CullMode: "front",
                    DepthTest: true,
                    DepthWrite: false,
                    Blend: true),
            ],
            new(MaterialCapabilityStatus.Supported, MaterialCapabilityStatus.Unsupported, MaterialCapabilityStatus.Unsupported,
                "16-step volumetric raymarch, Beer-Lambert optical absorption, and phase scattering execute via gltf/volume.")),
    ];

    private static readonly MaterialDomainDefinition[] DomainList =
    [
        new(
            MaterialDomainId.Surface,
            "surface",
            "Surface",
            "3D and 2D geometry surfaces rendered into opaque, cutout, or blended scene passes.",
            MaterialModelId.Pbr,
            SupportsVertexOffset: true,
            SupportsDepthOffset: true,
            DomainCapabilities(MaterialDomainId.Surface,
                "Full surface lighting, cutout, alpha blend, and multi-pass outline execution.")),
        new(
            MaterialDomainId.Decal,
            "decal",
            "Decal",
            "Overlay projection surfaces with depth-biased blending onto existing geometry.",
            MaterialModelId.Decal,
            SupportsVertexOffset: true,
            SupportsDepthOffset: true,
            DomainCapabilities(MaterialDomainId.Decal,
                "Decal blending, angle fade, and depth bias execute via gltf/decal.")),
        new(
            MaterialDomainId.PostProcess,
            "post-process",
            "Post-Process",
            "Screen-space full-frame compositing and color grading contract.",
            MaterialModelId.PostProcess,
            SupportsVertexOffset: false,
            SupportsDepthOffset: true,
            DomainCapabilities(MaterialDomainId.PostProcess,
                "Color grading, tint, vignette, and blend factor execute via post-process/contract.")),
        new(
            MaterialDomainId.Volume,
            "volume",
            "Volume",
            "Volumetric density raymarching with Beer-Lambert absorption and Henyey-Greenstein phase scattering.",
            MaterialModelId.Volume,
            SupportsVertexOffset: false,
            SupportsDepthOffset: false,
            DomainCapabilities(MaterialDomainId.Volume,
                "Volumetric raymarch pass executes Beer-Lambert density and anisotropic scattering via gltf/volume.")),
    ];

    private static readonly FrozenDictionary<MaterialDomainId, MaterialDomainDefinition> DomainsByEnum =
        DomainList.ToFrozenDictionary(static d => d.DomainId);

    private static readonly FrozenDictionary<string, MaterialDomainDefinition> DomainsById =
        DomainList.ToFrozenDictionary(static d => d.Id, StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<MaterialModelId, MaterialModelDefinition> ModelsByEnum =
        ModelList.ToFrozenDictionary(static m => m.ModelId);

    private static readonly FrozenDictionary<string, MaterialModelDefinition> ModelsById =
        ModelList.ToFrozenDictionary(static m => m.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>Ordered catalog of all 13 built-in Material Contract models.</summary>
    public static IReadOnlyList<MaterialModelDefinition> Models => ModelList;

    /// <summary>Returns the definition for <paramref name="modelId"/>.</summary>
    public static MaterialModelDefinition GetModel(MaterialModelId modelId) => ModelsByEnum[modelId];

    /// <summary>Resolves a model definition by its lowercase wire identifier (e.g. "pbr", "post-process").</summary>
    public static bool TryGetModel(string id, out MaterialModelDefinition? model)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            model = null;
            return false;
        }

        return ModelsById.TryGetValue(id.Trim(), out model);
    }

    /// <summary>Ordered catalog of the 4 Material Contract render domains.</summary>
    public static IReadOnlyList<MaterialDomainDefinition> Domains => DomainList;

    /// <summary>Returns the domain definition for <paramref name="domain"/>.</summary>
    public static MaterialDomainDefinition GetDomain(MaterialDomainId domain) => DomainsByEnum[domain];

    /// <summary>Resolves a domain definition by its lowercase wire identifier (e.g. "surface", "post-process").</summary>
    public static bool TryGetDomain(string id, out MaterialDomainDefinition? domain)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            domain = null;
            return false;
        }

        return DomainsById.TryGetValue(id.Trim(), out domain);
    }

    /// <summary>Whether the domain can execute a vertex-stage offset at all.</summary>
    public static bool SupportsVertexOffset(MaterialDomainId domain) => DomainsByEnum[domain].SupportsVertexOffset;

    /// <summary>Whether the domain can execute a fragment-stage depth offset at all.</summary>
    public static bool SupportsDepthOffset(MaterialDomainId domain) => DomainsByEnum[domain].SupportsDepthOffset;

    /// <summary>Maps a wire shader id (including variants like <c>gltf/pbr/blend</c>) back to its canonical model.</summary>
    public static MaterialModelId ResolveModelFromShaderId(string? shaderId, MaterialModelId fallback = MaterialModelId.Pbr)
    {
        if (string.IsNullOrWhiteSpace(shaderId))
        {
            return fallback;
        }

        string trimmed = shaderId.Trim();
        if (trimmed.StartsWith("gltf/unlit", StringComparison.Ordinal)) return MaterialModelId.Unlit;
        if (trimmed.StartsWith("gltf/toon", StringComparison.Ordinal)) return MaterialModelId.Toon;
        if (trimmed.StartsWith("gltf/hair", StringComparison.Ordinal)) return MaterialModelId.Hair;
        if (trimmed.StartsWith("gltf/cloth", StringComparison.Ordinal)) return MaterialModelId.Cloth;
        if (trimmed.StartsWith("gltf/water", StringComparison.Ordinal)) return MaterialModelId.Water;
        if (trimmed.StartsWith("gltf/foliage", StringComparison.Ordinal)) return MaterialModelId.Foliage;
        if (trimmed.StartsWith("Render2D/Sprite", StringComparison.Ordinal)) return MaterialModelId.Sprite;
        if (trimmed.StartsWith("gltf/particle", StringComparison.Ordinal)) return MaterialModelId.Particle;
        if (trimmed.StartsWith("gltf/decal", StringComparison.Ordinal)) return MaterialModelId.Decal;
        if (trimmed.StartsWith("post-process/", StringComparison.Ordinal)) return MaterialModelId.PostProcess;
        if (trimmed.StartsWith("gltf/volume", StringComparison.Ordinal)) return MaterialModelId.Volume;
        return MaterialModelId.Pbr;
    }

    /// <summary>
    /// Builds a domain capability row from <see cref="ResolveDomainCapability"/> instead of storing a
    /// second hand-typed matrix, so a domain can never report two different capability truths.
    /// </summary>
    private static MaterialProfileCapabilities DomainCapabilities(MaterialDomainId domain, string notes) =>
        new(
            ResolveDomainCapability(domain, MaterialRenderProfileId.WebGl2Standard),
            ResolveDomainCapability(domain, MaterialRenderProfileId.WebGl2Minimal),
            ResolveDomainCapability(domain, MaterialRenderProfileId.Native),
            notes);

    /// <summary>Resolves the render domain capability for a target Render Profile.</summary>
    public static MaterialCapabilityStatus ResolveDomainCapability(
        MaterialDomainId domain,
        MaterialRenderProfileId profile) => domain switch
    {
        MaterialDomainId.Surface => MaterialCapabilityStatus.Supported,
        MaterialDomainId.Decal => profile == MaterialRenderProfileId.WebGl2Minimal
            ? MaterialCapabilityStatus.Unsupported
            : MaterialCapabilityStatus.Supported,
        MaterialDomainId.PostProcess => profile == MaterialRenderProfileId.WebGl2Minimal
            ? MaterialCapabilityStatus.Partial
            : MaterialCapabilityStatus.Supported,
        MaterialDomainId.Volume => profile == MaterialRenderProfileId.WebGl2Standard
            ? MaterialCapabilityStatus.Supported
            : MaterialCapabilityStatus.Unsupported,
        _ => MaterialCapabilityStatus.Unsupported
    };

    /// <summary>Resolves model capability under a Render Profile.</summary>
    public static MaterialCapabilityStatus ResolveModelCapability(
        MaterialModelId modelId,
        MaterialRenderProfileId profile)
    {
        MaterialModelDefinition def = GetModel(modelId);
        return profile switch
        {
            MaterialRenderProfileId.WebGl2Standard => def.Capabilities.WebGl2Standard,
            MaterialRenderProfileId.WebGl2Minimal => def.Capabilities.WebGl2Minimal,
            MaterialRenderProfileId.Native => def.Capabilities.Native,
            _ => MaterialCapabilityStatus.Unsupported
        };
    }

    /// <summary>Resolves capability status for a specific Output Slot under a Render Profile.</summary>
    public static MaterialCapabilityStatus ResolveSlotCapability(
        MaterialModelId modelId,
        string slotKey,
        MaterialRenderProfileId profile)
    {
        MaterialModelDefinition def = GetModel(modelId);
        MaterialOutputSlot? slot = null;
        for (int i = 0; i < def.OutputSlots.Count; i++)
        {
            if (string.Equals(def.OutputSlots[i].Key, slotKey, StringComparison.Ordinal))
            {
                slot = def.OutputSlots[i];
                break;
            }
        }

        if (slot is null)
        {
            return MaterialCapabilityStatus.Unsupported;
        }

        MaterialCapabilityStatus domainCap = ResolveDomainCapability(def.Domain, profile);
        if (domainCap == MaterialCapabilityStatus.Unsupported)
        {
            return MaterialCapabilityStatus.Unsupported;
        }

        if (profile == MaterialRenderProfileId.WebGl2Minimal &&
            slot.Key is "clearcoat" or "clearcoatRoughness" or "clearcoatNormal" or "clearcoatNormalScale"
                or "sheen" or "sheenColor" or "sheenRoughness" or "anisotropy" or "anisotropyRotation"
                or "subsurface" or "subsurfaceColor" or "subsurfaceThickness" or "iridescence"
                or "iridescenceIor" or "iridescenceThickness" or "transmission" or "ior")
        {
            return MaterialCapabilityStatus.Unsupported;
        }

        return slot.Capability;
    }

    /// <summary>Converts the model's Pass Plan into runtime <see cref="SceneMaterialPass"/> instances.</summary>
    public static SceneMaterialPass[] BuildPassesFromPlan(MaterialModelId modelId, string? primaryShaderOverride = null)
    {
        MaterialModelDefinition def = GetModel(modelId);
        var passes = new SceneMaterialPass[def.PassPlan.Count];
        for (int i = 0; i < def.PassPlan.Count; i++)
        {
            MaterialPassPlanEntry entry = def.PassPlan[i];
            string? shaderId = entry.Phase == "default" && !string.IsNullOrWhiteSpace(primaryShaderOverride)
                ? primaryShaderOverride
                : entry.ShaderId ?? (entry.Phase == "default" ? def.DefaultShaderId : null);

            bool? cull = entry.CullMode switch
            {
                "none" => false,
                "front" or "back" => true,
                _ => null
            };

            passes[i] = new SceneMaterialPass(
                id: entry.Id,
                priority: i,
                depthTest: entry.DepthTest,
                depthWrite: entry.DepthWrite,
                cull: cull,
                blend: entry.Blend,
                shaderId: shaderId,
                phase: entry.Phase,
                cullMode: entry.CullMode,
                enabledWhenUniformNonZero: entry.EnabledWhenUniformNonZero);
        }

        return passes;
    }

    /// <summary>Maps a wire render profile id (e.g. "webgl2-minimal", "native") safely.</summary>
    public static MaterialRenderProfileId ParseRenderProfile(string? profileId) => profileId?.Trim().ToUpperInvariant() switch
    {
        "WEBGL2-MINIMAL" => MaterialRenderProfileId.WebGl2Minimal,
        "NATIVE" => MaterialRenderProfileId.Native,
        _ => MaterialRenderProfileId.WebGl2Standard
    };

    private static MaterialOutputSlot Slot(
        string key,
        string label,
        MaterialStageId stage,
        string section,
        string valueType,
        string semantic,
        string? bindingKey = null,
        string? defaultValue = null,
        bool optional = false,
        bool advanced = false,
        MaterialCapabilityStatus capability = MaterialCapabilityStatus.Supported) =>
        new(key, label, stage, section, valueType, semantic, bindingKey, defaultValue, optional, advanced, capability);

    private static MaterialOutputSlot VertexOffsetSlot() =>
        Slot("vertexOffset", "Vertex Offset", MaterialStageId.Vertex, "vertex", "vec3", "vertex.offset",
            "_VertexOffset", "[0, 0, 0]", optional: true, capability: MaterialCapabilityStatus.Partial);

    private static MaterialOutputSlot DepthOffsetSlot(string section = "advanced") =>
        Slot("depthOffset", "Depth Offset", MaterialStageId.Fragment, section, "float", "fragment.depthOffset",
            "_DepthOffset", "0", optional: true, advanced: section == "advanced", capability: MaterialCapabilityStatus.Partial);

    private static List<MaterialOutputSlot> BaseSurfaceSlots(bool includeNormal = true, bool includeOcclusion = true, bool includeOpacityMask = true)
    {
        var list = new List<MaterialOutputSlot>
        {
            Slot("baseColor", "Base Color", MaterialStageId.Fragment, "surface", "vec3", "surface.baseColor", "_BaseColorFactor", "[1, 1, 1]")
        };
        if (includeNormal)
        {
            list.Add(Slot("normal", "Normal", MaterialStageId.Fragment, "surface", "vec3", "surface.normal", "_NormalTexture", "[0.5, 0.5, 1]", optional: true));
        }
        if (includeOcclusion)
        {
            list.Add(Slot("ambientOcclusion", "Ambient Occlusion", MaterialStageId.Fragment, "surface", "float", "surface.ambientOcclusion", "_OcclusionFactor", "1", optional: true));
        }
        list.Add(Slot("opacity", "Opacity", MaterialStageId.Fragment, "surface", "float", "surface.opacity", "_OpacityFactor", "1", optional: true));
        if (includeOpacityMask)
        {
            list.Add(Slot("opacityMask", "Opacity Mask", MaterialStageId.Fragment, "surface", "float", "surface.opacityMask", "_AlphaCutoff", "0.5", optional: true));
        }
        list.Add(Slot("opacityMap", "Opacity Map", MaterialStageId.Fragment, "surface", "tex", "surface.opacityMap", "_OpacityTexture", optional: true));
        list.Add(Slot("emission", "Emission", MaterialStageId.Fragment, "surface", "vec3", "surface.emission", "_EmissiveFactor", "[0, 0, 0]", optional: true));
        list.Add(Slot("emissionIntensity", "Emission Intensity", MaterialStageId.Fragment, "surface", "float", "surface.emissionIntensity", "_EmissiveIntensity", "1", optional: true));
        return list;
    }

    private static MaterialOutputSlot[] BuildPbrSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots();
        slots.Add(Slot("metallic", "Metallic", MaterialStageId.Fragment, "surface", "float", "surface.metallic", "_MetallicFactor", "0", optional: true));
        slots.Add(Slot("roughness", "Roughness", MaterialStageId.Fragment, "surface", "float", "surface.roughness", "_RoughnessFactor", "0.5", optional: true));
        slots.Add(Slot("clearcoat", "Clearcoat", MaterialStageId.Fragment, "advanced", "float", "pbr.clearcoat", "_ClearcoatFactor", "0", optional: true, advanced: true));
        slots.Add(Slot("clearcoatRoughness", "Clearcoat Roughness", MaterialStageId.Fragment, "advanced", "float", "pbr.clearcoatRoughness", "_ClearcoatRoughnessFactor", "0", optional: true, advanced: true));
        slots.Add(Slot("clearcoatNormal", "Clearcoat Normal", MaterialStageId.Fragment, "advanced", "vec3", "pbr.clearcoatNormal", "_ClearcoatNormalTexture", "[0.5, 0.5, 1]", optional: true, advanced: true));
        slots.Add(Slot("clearcoatNormalScale", "Clearcoat Normal Scale", MaterialStageId.Fragment, "advanced", "float", "pbr.clearcoatNormalScale", "_ClearcoatNormalTexture_Scale", "1", optional: true, advanced: true));
        slots.Add(Slot("sheen", "Sheen", MaterialStageId.Fragment, "advanced", "float", "pbr.sheen", "_SheenFactor", "0", optional: true, advanced: true));
        slots.Add(Slot("sheenColor", "Sheen Color", MaterialStageId.Fragment, "advanced", "vec3", "pbr.sheenColor", "_SheenColorFactor", "[1, 1, 1]", optional: true, advanced: true));
        slots.Add(Slot("sheenRoughness", "Sheen Roughness", MaterialStageId.Fragment, "advanced", "float", "pbr.sheenRoughness", "_SheenRoughnessFactor", "0.5", optional: true, advanced: true));
        slots.Add(Slot("anisotropy", "Anisotropy", MaterialStageId.Fragment, "advanced", "float", "pbr.anisotropy", "_AnisotropyFactor", "0", optional: true, advanced: true));
        slots.Add(Slot("anisotropyRotation", "Anisotropy Rotation", MaterialStageId.Fragment, "advanced", "float", "pbr.anisotropyRotation", "_AnisotropyRotation", "0", optional: true, advanced: true));
        slots.Add(Slot("subsurface", "Subsurface", MaterialStageId.Fragment, "advanced", "float", "pbr.subsurface", "_SubsurfaceFactor", "0", optional: true, advanced: true, capability: MaterialCapabilityStatus.Partial));
        slots.Add(Slot("subsurfaceColor", "Subsurface Color", MaterialStageId.Fragment, "advanced", "vec3", "pbr.subsurfaceColor", "_SubsurfaceColorFactor", "[1, 0.8, 0.6]", optional: true, advanced: true, capability: MaterialCapabilityStatus.Partial));
        slots.Add(Slot("subsurfaceThickness", "Subsurface Thickness", MaterialStageId.Fragment, "advanced", "float", "pbr.subsurfaceThickness", "_SubsurfaceThickness", "1", optional: true, advanced: true, capability: MaterialCapabilityStatus.Partial));
        slots.Add(Slot("iridescence", "Iridescence", MaterialStageId.Fragment, "advanced", "float", "pbr.iridescence", "_IridescenceFactor", "0", optional: true, advanced: true));
        slots.Add(Slot("iridescenceIor", "Iridescence IOR", MaterialStageId.Fragment, "advanced", "float", "pbr.iridescenceIor", "_IridescenceIor", "1.3", optional: true, advanced: true));
        slots.Add(Slot("iridescenceThickness", "Iridescence Thickness", MaterialStageId.Fragment, "advanced", "float", "pbr.iridescenceThickness", "_IridescenceThickness", "400", optional: true, advanced: true));
        slots.Add(Slot("transmission", "Transmission", MaterialStageId.Fragment, "advanced", "float", "pbr.transmission", "_TransmissionFactor", "0", optional: true, advanced: true, capability: MaterialCapabilityStatus.Partial));
        slots.Add(Slot("ior", "IOR", MaterialStageId.Fragment, "advanced", "float", "pbr.ior", "_IorFactor", "1.5", optional: true, advanced: true));
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static MaterialOutputSlot[] BuildUnlitSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots(includeNormal: false, includeOcclusion: false);
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static MaterialOutputSlot[] BuildToonSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots();
        slots.Add(Slot("shadowColor", "Shadow Color", MaterialStageId.Fragment, "toon", "vec3", "toon.shadowColor", "_ShadowColor", "[0.16, 0.14, 0.24]", optional: true));
        slots.Add(Slot("shadowThreshold", "Shadow Threshold", MaterialStageId.Fragment, "toon", "float", "toon.shadowThreshold", "_ShadowThreshold", "0.52", optional: true));
        slots.Add(Slot("shadowSmoothness", "Shadow Smoothness", MaterialStageId.Fragment, "toon", "float", "toon.shadowSmoothness", "_ShadowSmoothness", "0.06", optional: true));
        slots.Add(Slot("highlightColor", "Highlight Color", MaterialStageId.Fragment, "toon", "vec3", "toon.highlightColor", "_HighlightColor", "[1, 0.96, 0.88]", optional: true));
        slots.Add(Slot("highlightThreshold", "Highlight Threshold", MaterialStageId.Fragment, "toon", "float", "toon.highlightThreshold", "_HighlightThreshold", "0.88", optional: true));
        slots.Add(Slot("rimColor", "Rim Color", MaterialStageId.Fragment, "toon", "vec3", "toon.rimColor", "_RimColor", "[0.78, 0.88, 1]", optional: true));
        slots.Add(Slot("rimThreshold", "Rim Threshold", MaterialStageId.Fragment, "toon", "float", "toon.rimThreshold", "_RimThreshold", "0.58", optional: true));
        slots.Add(Slot("rimSmoothness", "Rim Smoothness", MaterialStageId.Fragment, "toon", "float", "toon.rimSmoothness", "_RimSmoothness", "0.14", optional: true));
        slots.Add(Slot("outlineColor", "Outline Color", MaterialStageId.Fragment, "outline", "vec3", "outline.color", "_OutlineColor", "[0.06, 0.06, 0.08]", optional: true));
        slots.Add(Slot("outlineWidth", "Outline Width", MaterialStageId.Fragment, "outline", "float", "outline.width", "_OutlineWidth", "0.025", optional: true, capability: MaterialCapabilityStatus.Partial));
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static MaterialOutputSlot[] BuildHairSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots();
        slots.Add(Slot("roughness", "Roughness", MaterialStageId.Fragment, "surface", "float", "surface.roughness", "_RoughnessFactor", "0.38", optional: true));
        slots.Add(Slot("specularTint", "Primary Specular Tint", MaterialStageId.Fragment, "hair", "vec3", "hair.specularTint", "_HairSpecularTint", "[0.95, 0.85, 0.72]", optional: true));
        slots.Add(Slot("secondarySpecularTint", "Secondary Specular Tint", MaterialStageId.Fragment, "hair", "vec3", "hair.secondarySpecularTint", "_HairSecondarySpecularTint", "[0.75, 0.52, 0.36]", optional: true));
        slots.Add(Slot("specularShift", "Highlight Shift", MaterialStageId.Fragment, "hair", "float", "hair.specularShift", "_HairSpecularShift", "0.18", optional: true));
        slots.Add(Slot("anisotropy", "Strand Anisotropy", MaterialStageId.Fragment, "hair", "float", "hair.anisotropy", "_AnisotropyFactor", "0.85", optional: true));
        slots.Add(Slot("scatter", "Back Scatter", MaterialStageId.Fragment, "hair", "float", "hair.scatter", "_SubsurfaceFactor", "0.25", optional: true));
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static MaterialOutputSlot[] BuildClothSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots();
        slots.Add(Slot("roughness", "Roughness", MaterialStageId.Fragment, "surface", "float", "surface.roughness", "_RoughnessFactor", "0.75", optional: true));
        slots.Add(Slot("sheenColor", "Fuzz / Sheen Color", MaterialStageId.Fragment, "cloth", "vec3", "cloth.sheenColor", "_SheenColorFactor", "[0.85, 0.82, 0.9]", optional: true));
        slots.Add(Slot("sheenRoughness", "Fuzz Roughness", MaterialStageId.Fragment, "cloth", "float", "cloth.sheenRoughness", "_SheenRoughnessFactor", "0.55", optional: true));
        slots.Add(Slot("subsurfaceColor", "Scatter Tint", MaterialStageId.Fragment, "cloth", "vec3", "cloth.subsurfaceColor", "_SubsurfaceColorFactor", "[0.9, 0.75, 0.7]", optional: true));
        slots.Add(Slot("subsurface", "Scatter Wrap", MaterialStageId.Fragment, "cloth", "float", "cloth.subsurface", "_SubsurfaceFactor", "0.22", optional: true));
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static MaterialOutputSlot[] BuildWaterSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots(includeOcclusion: false, includeOpacityMask: false);
        slots.Add(Slot("roughness", "Surface Roughness", MaterialStageId.Fragment, "surface", "float", "surface.roughness", "_RoughnessFactor", "0.08", optional: true));
        slots.Add(Slot("deepColor", "Deep Color", MaterialStageId.Fragment, "water", "vec3", "water.deepColor", "_WaterDeepColor", "[0.03, 0.16, 0.28]", optional: true));
        slots.Add(Slot("shallowColor", "Shallow Color", MaterialStageId.Fragment, "water", "vec3", "water.shallowColor", "_WaterShallowColor", "[0.12, 0.56, 0.64]", optional: true));
        slots.Add(Slot("fresnelPower", "Fresnel Power", MaterialStageId.Fragment, "water", "float", "water.fresnelPower", "_WaterFresnelPower", "4", optional: true));
        slots.Add(Slot("rippleSpeed", "Ripple Speed", MaterialStageId.Fragment, "water", "float", "water.rippleSpeed", "_WaterRippleSpeed", "1.1", optional: true));
        slots.Add(Slot("rippleScale", "Ripple Scale", MaterialStageId.Fragment, "water", "float", "water.rippleScale", "_WaterRippleScale", "8", optional: true));
        slots.Add(Slot("waveAmplitude", "Wave Amplitude", MaterialStageId.Vertex, "vertex", "float", "water.waveAmplitude", "_WaterWaveAmplitude", "0.06", optional: true));
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static MaterialOutputSlot[] BuildFoliageSlots()
    {
        List<MaterialOutputSlot> slots = BaseSurfaceSlots();
        slots.Add(Slot("roughness", "Roughness", MaterialStageId.Fragment, "surface", "float", "surface.roughness", "_RoughnessFactor", "0.65", optional: true));
        slots.Add(Slot("translucencyColor", "Translucency Color", MaterialStageId.Fragment, "foliage", "vec3", "foliage.translucencyColor", "_SubsurfaceColorFactor", "[0.48, 0.85, 0.28]", optional: true));
        slots.Add(Slot("translucencyStrength", "Translucency", MaterialStageId.Fragment, "foliage", "float", "foliage.translucency", "_SubsurfaceFactor", "0.55", optional: true));
        slots.Add(Slot("windStrength", "Wind Sway Strength", MaterialStageId.Vertex, "vertex", "float", "foliage.windStrength", "_WindStrength", "0.14", optional: true));
        slots.Add(Slot("windSpeed", "Wind Speed", MaterialStageId.Vertex, "vertex", "float", "foliage.windSpeed", "_WindSpeed", "1.8", optional: true));
        slots.Add(DepthOffsetSlot());
        slots.Add(VertexOffsetSlot());
        return [.. slots];
    }

    private static IReadOnlyList<MaterialOutputSlot> BuildSpriteSlots() =>
    [
        ..BaseSurfaceSlots(includeNormal: false, includeOcclusion: false),
        Slot("uvScale", "UV Scale", MaterialStageId.Fragment, "sprite", "vec2", "sprite.uvScale", "_SpriteUvScale", "[1, 1]", optional: true),
        Slot("rimGlow", "Sprite Glow Rim", MaterialStageId.Fragment, "sprite", "float", "sprite.rimGlow", "_SpriteGlow", "0", optional: true),
        VertexOffsetSlot(),
    ];

    private static IReadOnlyList<MaterialOutputSlot> BuildParticleSlots() =>
    [
        ..BaseSurfaceSlots(includeNormal: false, includeOcclusion: false),
        Slot("softParticleFade", "Soft Edge Fade", MaterialStageId.Fragment, "particle", "float", "particle.softFade", "_ParticleSoftFade", "1", optional: true),
        Slot("edgeFresnel", "Edge Fresnel", MaterialStageId.Fragment, "particle", "float", "particle.edgeFresnel", "_ParticleFresnel", "0", optional: true),
        VertexOffsetSlot(),
    ];

    private static IReadOnlyList<MaterialOutputSlot> BuildComposableSlots() =>
    [
        Slot("surfaceAttributes", "Surface Attributes", MaterialStageId.Fragment, "composable", "surfaceAttributes", "surface.attributes", "_SurfaceAttributes", optional: true),
        ..BuildPbrSlots(),
    ];

    private static IReadOnlyList<MaterialOutputSlot> BuildDecalSlots() =>
    [
        ..BaseSurfaceSlots(includeOcclusion: true, includeOpacityMask: true),
        Slot("metallic", "Metallic", MaterialStageId.Fragment, "surface", "float", "surface.metallic", "_MetallicFactor", "0", optional: true),
        Slot("roughness", "Roughness", MaterialStageId.Fragment, "surface", "float", "surface.roughness", "_RoughnessFactor", "0.5", optional: true),
        Slot("decalBlendWeight", "Decal Blend Weight", MaterialStageId.Fragment, "decal", "float", "decal.blendWeight", "_DecalBlendWeight", "1", optional: true),
        Slot("decalAngleFade", "Angle Fade", MaterialStageId.Fragment, "decal", "float", "decal.angleFade", "_DecalAngleFade", "0.25", optional: true),
        DepthOffsetSlot("decal"),
        VertexOffsetSlot(),
    ];

    private static IReadOnlyList<MaterialOutputSlot> BuildPostProcessSlots() =>
    [
        ..BaseSurfaceSlots(includeNormal: false, includeOcclusion: false, includeOpacityMask: false),
        Slot("postTintColor", "Grade Tint", MaterialStageId.Fragment, "post-process", "vec3", "postProcess.tintColor", "_PostTintColor", "[1, 1, 1]", optional: true),
        Slot("vignetteIntensity", "Vignette Intensity", MaterialStageId.Fragment, "post-process", "float", "postProcess.vignette", "_PostVignetteIntensity", "0.25", optional: true),
        Slot("saturation", "Saturation", MaterialStageId.Fragment, "post-process", "float", "postProcess.saturation", "_PostSaturation", "1", optional: true),
        Slot("contrast", "Contrast", MaterialStageId.Fragment, "post-process", "float", "postProcess.contrast", "_PostContrast", "1", optional: true),
        Slot("blendFactor", "Blend Factor", MaterialStageId.Fragment, "post-process", "float", "postProcess.blendFactor", "_PostBlendFactor", "1", optional: true),
        DepthOffsetSlot("post-process"),
    ];

    private static IReadOnlyList<MaterialOutputSlot> BuildVolumeSlots() =>
    [
        Slot("vertexOffset", "Vertex Offset", MaterialStageId.Vertex, "vertex", "vec3", "vertex.offset",
            "_VertexOffset", "[0, 0, 0]", optional: true, capability: MaterialCapabilityStatus.Unsupported),
        Slot("baseColor", "Albedo Scatter", MaterialStageId.Fragment, "volume", "vec3", "volume.albedo", "_BaseColorFactor", "[0.85, 0.9, 0.95]"),
        Slot("volumeDensity", "Volume Density", MaterialStageId.Fragment, "volume", "float", "volume.density", "_VolumeDensity", "1.2", optional: true),
        Slot("volumeAbsorption", "Absorption Rate", MaterialStageId.Fragment, "volume", "float", "volume.absorption", "_VolumeAbsorption", "0.85", optional: true),
        Slot("volumeScatterColor", "Scatter Tint", MaterialStageId.Fragment, "volume", "vec3", "volume.scatterColor", "_VolumeScatterColor", "[0.95, 0.98, 1]", optional: true),
        Slot("volumeAnisotropy", "Phase Anisotropy (g)", MaterialStageId.Fragment, "volume", "float", "volume.anisotropy", "_VolumeAnisotropy", "0.45", optional: true),
        Slot("emission", "Emission", MaterialStageId.Fragment, "volume", "vec3", "surface.emission", "_EmissiveFactor", "[0, 0, 0]", optional: true),
        Slot("emissionIntensity", "Emission Intensity", MaterialStageId.Fragment, "volume", "float", "surface.emissionIntensity", "_EmissiveIntensity", "1", optional: true, advanced: true),
    ];
}
