namespace Axrone.Scene.Gltf.Tests;

using Axrone.Scene.Assets;
using FluentAssertions;
using Xunit;

/// <summary>
/// Locks the engine-owned ("external") uniform declarations every built-in Material Contract model
/// shader must publish, so authored GLSL can read render target size, world object bounds, and the
/// main directional light without the material having to supply them.
/// </summary>
public sealed class SceneGltfModelShaderExternalUniformTests
{
    private static readonly string[] ExternalUniforms =
    [
        "_RenderTargetSize",
        "_ObjectBoundsCenter",
        "_ObjectBoundsSize",
        "_MainLightDirection",
        "_MainLightColor"
    ];

    [Theory]
    [InlineData("gltf/toon-outline")]
    [InlineData("gltf/hair")]
    [InlineData("gltf/cloth")]
    [InlineData("gltf/water")]
    [InlineData("gltf/foliage")]
    [InlineData("gltf/particle")]
    [InlineData("gltf/decal")]
    [InlineData("post-process/contract")]
    [InlineData("gltf/volume")]
    public void EveryBuiltInModelShader_UniformCatalogCarriesEveryExternalUniform(string shaderId)
    {
        SceneGltfModelShaders.TryCreate(shaderId, names: null, out SceneShaderDefinition? shader).Should().BeTrue();

        shader!.Uniforms.Should().Contain(ExternalUniforms);
    }

    [Theory]
    [InlineData("gltf/volume")]
    [InlineData("post-process/contract")]
    [InlineData("gltf/decal")]
    [InlineData("gltf/water")]
    public void EveryBuiltInModelShader_EmitsTypedExternalDeclarationsInFragmentStage(string shaderId)
    {
        SceneGltfModelShaders.TryCreate(shaderId, names: null, out SceneShaderDefinition? shader).Should().BeTrue();

        string fragment = shader!.FragmentSource;
        fragment.Should().Contain("uniform vec2 _RenderTargetSize;");
        fragment.Should().Contain("uniform vec3 _ObjectBoundsCenter;");
        fragment.Should().Contain("uniform vec3 _ObjectBoundsSize;");
        fragment.Should().Contain("uniform vec3 _MainLightDirection;");
        fragment.Should().Contain("uniform vec3 _MainLightColor;");
    }

    [Theory]
    [InlineData("gltf/volume")]
    [InlineData("post-process/contract")]
    [InlineData("gltf/toon-outline")]
    public void VertexStage_ReceivesObjectBoundsButNotScreenOrLightState(string shaderId)
    {
        SceneGltfModelShaders.TryCreate(shaderId, names: null, out SceneShaderDefinition? shader).Should().BeTrue();

        string vertex = shader!.VertexSource;
        vertex.Should().Contain("uniform vec3 _ObjectBoundsCenter;");
        vertex.Should().Contain("uniform vec3 _ObjectBoundsSize;");
        vertex.Should().NotContain("_RenderTargetSize");
        vertex.Should().NotContain("_MainLightDirection");
        vertex.Should().NotContain("_MainLightColor");
    }

    [Theory]
    [InlineData("_RenderTargetSize", SceneGltfShaderPropertyType.Vec2, SceneGltfShaderScope.Camera)]
    [InlineData("_ObjectBoundsCenter", SceneGltfShaderPropertyType.Vec3, SceneGltfShaderScope.Object)]
    [InlineData("_ObjectBoundsSize", SceneGltfShaderPropertyType.Vec3, SceneGltfShaderScope.Object)]
    [InlineData("_MainLightDirection", SceneGltfShaderPropertyType.Vec3, SceneGltfShaderScope.Frame)]
    [InlineData("_MainLightColor", SceneGltfShaderPropertyType.Vec3, SceneGltfShaderScope.Frame)]
    public void ExternalUniforms_AreTypedAndOwnedByTheEngineNotTheMaterial(
        string name,
        SceneGltfShaderPropertyType expectedType,
        SceneGltfShaderScope expectedScope)
    {
        SceneGltfShaderProperty[] properties = SceneGltfModelShaders.GetProperties(SceneGltfModelShaders.VolumeShaderName).ToArray();

        SceneGltfShaderProperty property = properties.Single(candidate => candidate.Name == name);
        property.Type.Should().Be(expectedType);
        property.Scope.Should().Be(expectedScope);
        property.Scope.Should().NotBe(SceneGltfShaderScope.Material);
    }

    [Fact]
    public void ObjectBounds_AreDeclaredInBothStagesSoVertexAndFragmentEffectsCanUseThem()
    {
        SceneGltfShaderProperty[] properties = SceneGltfModelShaders.GetProperties(SceneGltfModelShaders.WaterShaderName).ToArray();

        foreach (string name in new[] { "_ObjectBoundsCenter", "_ObjectBoundsSize" })
        {
            properties.Single(candidate => candidate.Name == name).Stages
                .Should().Be(SceneGltfShaderStage.Vertex | SceneGltfShaderStage.Fragment);
        }
    }

    [Fact]
    public void ExternalUniforms_PassTheImporterKnownPropertyPolicy()
    {
        foreach (string name in ExternalUniforms)
        {
            SceneGltfShaderProperties.IsKnownMaterialProperty(name).Should().BeTrue();
        }
    }
}
