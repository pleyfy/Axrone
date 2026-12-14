using Axrone.Numeric;
using Axrone.Physics3D;
using FluentAssertions;
using Xunit;

namespace Axrone.Physics3D.Tests;

/// <summary>
/// Serial-vs-parallel bit parity for the range-parallel integration paths:
/// per-body math is slot-local and relocation merging is slot-ordered, so a
/// multi-worker world must produce bit-identical frames to a serial world.
/// </summary>
public sealed class ParallelParity3DTests
{
    [Fact]
    public void ParallelIntegration_MatchesSerialBitForBit()
    {
        (Vec3[] serialPositions, Quat[] serialRotations) = RunScene(workerThreads: 1);
        (Vec3[] parallelPositions, Quat[] parallelRotations) = RunScene(workerThreads: 4);

        parallelPositions.Should().Equal(serialPositions);
        parallelRotations.Should().Equal(serialRotations);
    }

    private static (Vec3[] Positions, Quat[] Rotations) RunScene(int workerThreads)
    {
        using var world = new World(new WorldDef { WorkerThreads = workerThreads });
        BodyId ground = world.Bodies.Create(new BodyDef { Type = BodyType.Static });
        world.Shapes.AttachBox(world.Bodies, world.Broadphase, ground,
            new Vec3(0.0f, -1.0f, 0.0f), new Vec3(20.0f, 1.0f, 20.0f));

        var ids = new List<BodyId>();
        for (int i = 0; i < 300; i++)
        {
            BodyId ball = world.Bodies.Create(new BodyDef());
            world.Shapes.AttachSphere(world.Bodies, world.Broadphase, ball, Vec3.Zero, 0.5f);
            var position = new Vec3(
                ((i % 10) * 1.1f) - 5.0f,
                2.0f + ((i / 100) * 1.3f),
                (((i / 10) % 10) * 1.1f) - 5.0f);
            world.Bodies.SetTransform(ball, position, Quat.Identity);
            world.Bodies.SetLinearVelocity(ball, new Vec3(((i % 7) - 3) * 0.1f, 0.0f, ((i % 5) - 2) * 0.1f));
            world.Bodies.SetAngularVelocity(ball, new Vec3(0.1f * (i % 3), 0.2f, -0.1f * (i % 4)));
            ids.Add(ball);
        }

        // Kinematic movers exercise the relocation merge order.
        for (int i = 0; i < 20; i++)
        {
            BodyId mover = world.Bodies.Create(new BodyDef { Type = BodyType.Kinematic });
            world.Shapes.AttachSphere(world.Bodies, world.Broadphase, mover, Vec3.Zero, 0.4f);
            world.Bodies.SetTransform(mover, new Vec3(-4.0f + i, 3.0f, 4.0f), Quat.Identity);
            world.Bodies.SetLinearVelocity(mover, new Vec3(0.5f, 0.0f, -0.25f));
            ids.Add(mover);
        }

        for (int step = 0; step < 120; step++)
            world.Step(1.0f / 60.0f);

        var positions = new Vec3[ids.Count];
        var rotations = new Quat[ids.Count];
        for (int i = 0; i < ids.Count; i++)
        {
            RigidTransform3D transform = world.Bodies.GetTransform(ids[i]);
            positions[i] = transform.Position;
            rotations[i] = transform.Rotation;
        }

        return (positions, rotations);
    }
}
