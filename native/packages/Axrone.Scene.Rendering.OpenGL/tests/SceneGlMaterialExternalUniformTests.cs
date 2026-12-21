namespace Axrone.Scene.Rendering.OpenGL.Tests;

using Axrone.Geometry;
using Axrone.Numeric;
using Axrone.Scene;
using Axrone.Scene.Assets;
using Axrone.Scene.Rendering;
using Axrone.Scene.Rendering.OpenGL;
using FluentAssertions;
using Xunit;

/// <summary>
/// Covers the engine-owned external uniforms the draw executor binds on every material draw:
/// bounds resolution, main light normalisation, and the fact that a program which does not
/// declare an external uniform must not receive an upload for it.
/// </summary>
public sealed class SceneGlMaterialExternalUniformTests
{
    private const uint FloatVec3 = 0x8B51;
    private const uint FloatVec2 = 0x8B50;

    [Theory]
    [InlineData(0f, 2f, 0f, 0f, 1f, 0f)]
    [InlineData(2f, 0f, 0f, 1f, 0f, 0f)]
    [InlineData(0f, 0f, -4f, 0f, 0f, -1f)]
    public void ResolveMainLightDirection_NormalisesTheDirectionalVector(
        float x,
        float y,
        float z,
        float expectedX,
        float expectedY,
        float expectedZ)
    {
        Vec3 resolved = SceneGlDrawExecutor.ResolveMainLightDirection(new Vec3(x, y, z));

        resolved.X.Should().BeApproximately(expectedX, 1e-6f);
        resolved.Y.Should().BeApproximately(expectedY, 1e-6f);
        resolved.Z.Should().BeApproximately(expectedZ, 1e-6f);
    }

    [Fact]
    public void ResolveMainLightDirection_FallsBackToPlusYWhenNoMainLightExists()
    {
        SceneGlDrawExecutor.ResolveMainLightDirection(Vec3.Zero).Should().Be(new Vec3(0f, 1f, 0f));
    }

    [Fact]
    public void ResolveWorldBounds_TransformsTheMeshBoxByTheModelMatrix()
    {
        Aabb3D meshBounds = Aabb3D.FromCenterExtents(Vec3.Zero, new Vec3(1f, 1f, 1f));
        Mat4 model = Mat4.CreateTranslation(new Vec3(5f, 0f, 0f));

        Aabb3D world = SceneGlDrawExecutor.ResolveWorldBounds(new SceneRenderItem(), meshBounds, in model);

        world.Center.Should().Be(new Vec3(5f, 0f, 0f));
        world.Size.Should().Be(new Vec3(2f, 2f, 2f));
    }

    [Fact]
    public void ResolveWorldBounds_FallsBackToTheItemSphereWhenTheMeshBoxIsEmpty()
    {
        var item = new SceneRenderItem
        {
            HasBounds = true,
            WorldBounds = new BoundingSphere3(new Vec3(1f, 2f, 3f), 1f)
        };

        Aabb3D world = SceneGlDrawExecutor.ResolveWorldBounds(
            item,
            Aabb3D.FromCenterExtents(Vec3.Zero, Vec3.Zero),
            Mat4.Identity);

        world.Center.Should().Be(new Vec3(1f, 2f, 3f));
        world.Size.Should().Be(new Vec3(2f, 2f, 2f));
    }

    [Fact]
    public void ResolveWorldBounds_ReportsAUnitBoxWhenNothingIsAuthoritative()
    {
        Aabb3D world = SceneGlDrawExecutor.ResolveWorldBounds(
            new SceneRenderItem(),
            Aabb3D.FromCenterExtents(Vec3.Zero, Vec3.Zero),
            Mat4.Identity);

        world.Center.Should().Be(Vec3.Zero);
        world.Size.Should().Be(Vec3.One);
    }

    [Fact]
    public void ApplyExternalUniforms_UploadsEveryDeclaredExternalUniform()
    {
        using var fixture = new SceneGlFixture();
        RegisterExternalUniforms(fixture);
        using var shader = new SceneGlShader(fixture.Context, "material/external", "void main(){}", "void main(){}");
        SceneGlDrawExecutor.ExtractLighting(null, out SceneGlDrawExecutor.LightingValues lights);
        lights.DirectionalDirection = new Vec3(0f, 1f, 0f);
        lights.DirectionalColor = Vec3.One;

        Vec2 targetSize = new(1280f, 720f);
        Aabb3D bounds = Aabb3D.FromCenterExtents(new Vec3(2f, 3f, 4f), new Vec3(3f, 3f, 3f));

        fixture.Api.ClearCallLog();
        SceneGlDrawExecutor.ApplyExternalUniforms(shader, in targetSize, in bounds, in lights);

        CountUploads(fixture, "Uniform2(").Should().Be(1);
        CountUploads(fixture, "Uniform3(").Should().Be(4);
        fixture.Api.CallLog.Should().Contain(call => call.Contains("1280, 720", StringComparison.Ordinal));
        fixture.Api.CallLog.Should().Contain(call => call.Contains("2, 3, 4", StringComparison.Ordinal));
        fixture.Api.CallLog.Should().Contain(call => call.Contains("6, 6, 6", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplyExternalUniforms_SkipsExternalsTheProgramDoesNotDeclare()
    {
        using var fixture = new SceneGlFixture();
        using var shader = new SceneGlShader(fixture.Context, "material/absent", "void main(){}", "void main(){}");
        SceneGlDrawExecutor.ExtractLighting(null, out SceneGlDrawExecutor.LightingValues lights);

        Vec2 targetSize = new(640f, 480f);
        Aabb3D bounds = Aabb3D.FromCenterExtents(Vec3.Zero, new Vec3(0.5f, 0.5f, 0.5f));

        Action bind = () => SceneGlDrawExecutor.ApplyExternalUniforms(shader, in targetSize, in bounds, in lights);

        bind.Should().NotThrow();
        fixture.Api.CallLog.Should().NotContain(call => call.StartsWith("Uniform2(", StringComparison.Ordinal));
        fixture.Api.CallLog.Should().NotContain(call => call.StartsWith("Uniform3(", StringComparison.Ordinal));
    }

    [Fact]
    public void Render_BindsExternalUniformsForEachMaterialDraw()
    {
        using var fixture = new SceneGlFixture();
        RegisterExternalUniforms(fixture);
        using var cache = new SceneGlAssetCache(fixture.Context, fixture.Assets);
        _ = cache.UploadAll();
        using SceneWorld world = fixture.CreateWorld(out SceneEntity cameraEntity, out SceneEntity rendererEntity);
        SceneCameraFrame frame = new SceneCameraFrameCollector().Collect(world, cameraEntity, 1280, 720)!;
        var pass = new SceneRenderPassDefinition(SceneRenderPassIds.Main, clearMask: SceneClearMask.None);
        var frameState = new SceneRenderFrameState();
        frameState.Begin(1);
        var items = new[] { fixture.CreateItem(rendererEntity) };
        var executor = new SceneGlDrawExecutor(fixture.Context, cache);

        fixture.Api.ClearCallLog();
        int draws = executor.Render(world, frame, items, lighting: null, pass, frameState);

        draws.Should().Be(1);
        fixture.Api.CallLog.Should().Contain(call => call.Contains("1280, 720", StringComparison.Ordinal));
    }

    private static void RegisterExternalUniforms(SceneGlFixture fixture)
    {
        (string Name, int Size, uint Type)[] uniforms =
        [
            ("_RenderTargetSize", 1, FloatVec2),
            ("_ObjectBoundsCenter", 1, FloatVec3),
            ("_ObjectBoundsSize", 1, FloatVec3),
            ("_MainLightDirection", 1, FloatVec3),
            ("_MainLightColor", 1, FloatVec3)
        ];

        for (uint program = 1; program <= 512; program++)
        {
            fixture.Api.SetActiveUniforms(program, uniforms);
        }
    }

    private static int CountUploads(SceneGlFixture fixture, string prefix) =>
        fixture.Api.CallLog.Count(call => call.StartsWith(prefix, StringComparison.Ordinal));
}
