namespace Axrone.Physics3D;

using System.Buffers;
using System.Threading;

/// <summary>
/// Construction parameters of a world: gravity, solver sweeps, sleep tuning
/// and CCD subdivision. Guards live in the properties, so an invalid
/// combination is rejected at assignment.
/// </summary>
public readonly struct WorldDef
{
    /// <summary>Creates default parameters: earth-like gravity, sleeping on.</summary>
    public WorldDef()
    {
    }

    /// <summary>Gravitational acceleration; components must be finite.</summary>
    public Vec3 Gravity
    {
        get => field;
        init
        {
            if (float.IsNaN(value.X + value.Y + value.Z) || float.IsInfinity(value.X + value.Y + value.Z))
            {
                ThrowHelper.ThrowInvalidOperation("Gravity components must be finite.");
            }

            field = value;
        }
    } = new Vec3(0.0f, -10.0f, 0.0f); // Legacy default; web reference is -9.81 (see PhysicsConstants). Switching needs a tuning pass: -9.81 tunnels CylinderWorld_Drops_OnGround.

    /// <summary>Tuning of the broadphase tree.</summary>
    public TreeOptions BroadphaseOptions { get; init; } = new TreeOptions();

    /// <summary>Velocity sweeps per step; zero skips the velocity pass.</summary>
    public int VelocityIterations
    {
        get => field;
        init
        {
            if (value < 0)
            {
                ThrowHelper.ThrowInvalidOperation("Velocity iterations must not be negative.");
            }

            field = value;
        }
    } = 8;

    /// <summary>Position sweeps per step; zero skips the position pass.</summary>
    public int PositionIterations
    {
        get => field;
        init
        {
            if (value < 0)
            {
                ThrowHelper.ThrowInvalidOperation("Position iterations must not be negative.");
            }

            field = value;
        }
    } = 3;

    /// <summary>Quiet seconds before a body sleeps; strictly positive.</summary>
    public float TimeToSleep
    {
        get => field;
        init
        {
            if (!(value > 0.0f) || float.IsNaN(value))
            {
                ThrowHelper.ThrowInvalidOperation("Time to sleep must be positive.");
            }

            field = value;
        }
    } = PhysicsConstants.SleepTime;

    /// <summary>Linear speed below which a body counts as quiet; never negative.</summary>
    public float LinearSleepTolerance
    {
        get => field;
        init
        {
            if (value < 0.0f || float.IsNaN(value))
            {
                ThrowHelper.ThrowInvalidOperation("Linear sleep tolerance must not be negative.");
            }

            field = value;
        }
    } = PhysicsConstants.LinearSleepTolerance;

    /// <summary>Angular speed below which a body counts as quiet; never negative.</summary>
    public float AngularSleepTolerance
    {
        get => field;
        init
        {
            if (value < 0.0f || float.IsNaN(value))
            {
                ThrowHelper.ThrowInvalidOperation("Angular sleep tolerance must not be negative.");
            }

            field = value;
        }
    } = PhysicsConstants.AngularSleepTolerance;

    /// <summary>Bullet translation covered per CCD substep; strictly positive.</summary>
    public float CcdSweepStep
    {
        get => field;
        init
        {
            if (!(value > 0.0f) || float.IsNaN(value) || float.IsInfinity(value))
            {
                ThrowHelper.ThrowInvalidOperation("CCD sweep step must be positive.");
            }

            field = value;
        }
    } = 0.5f;

    /// <summary>CCD substep cap per step; at least one.</summary>
    public int MaxCcdSubsteps
    {
        get => field;
        init
        {
            if (value < 1)
            {
                ThrowHelper.ThrowInvalidOperation("CCD substep cap must be at least one.");
            }

            field = value;
        }
    } = PhysicsConstants.MaxSubSteps;

    /// <summary>
    /// Solver capabilities. The shipped 3D default is the shared steady-state
    /// set plus <see cref="SolverFlags.ContinuousDetection"/>, so sweep-marked
    /// bodies keep being subdivided; clearing <see cref="SolverFlags"/> members
    /// takes the matching pass out of the step.
    /// </summary>
    public SolverFlags Flags { get; init; } = SolverFlags.Default | SolverFlags.ContinuousDetection;

    /// <summary>Whether each step clears accumulated forces after applying them.</summary>
    public bool AutoClearForces { get; init; } = true;

    /// <summary>Worker thread count for parallel narrowphase and island solving (1 = serial).</summary>
    public int WorkerThreads
    {
        get => field;
        init
        {
            if (value < 1)
            {
                ThrowHelper.ThrowInvalidOperation("Worker threads must be at least 1.");
            }

            field = value;
        }
    } = 1;
}

/// <summary>
/// Pair lifecycle notice: a shape pair started, persisted or stopped
/// overlapping. Events accumulate across the step and clear at the start of
/// the next one; read them after <see cref="World.Step"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct ContactEvent(ShapeId ShapeA, ShapeId ShapeB, BodyId BodyA, BodyId BodyB, ContactEventType Type);

/// <summary>
/// Trigger notice for a sensor pair: enter on first overlap, stay while the
/// overlap persists, exit when it drops out. Events accumulate across the
/// step and clear at the start of the next one; read them after
/// <see cref="World.Step"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct SensorEvent(ShapeId ShapeA, ShapeId ShapeB, BodyId BodyA, BodyId BodyB, SensorEventType Type);

/// <summary>
/// Post-solve notice for a solid pair: the impulses the solver accumulated
/// at every contact point. Tangent slots carry the combined magnitude of the
/// two friction channels. Notices accumulate across the step and clear at the
/// start of the next one; read them after <see cref="World.Step(float)"/>.
/// </summary>
public readonly record struct ContactImpulseEvent(
    ShapeId ShapeA,
    ShapeId ShapeB,
    BodyId BodyA,
    BodyId BodyB,
    int PointCount,
    float NormalImpulse0,
    float TangentImpulse0,
    float NormalImpulse1,
    float TangentImpulse1)
{
    /// <summary>Accumulated normal impulse of contact point <paramref name="index"/>.</summary>
    /// <param name="index">Point index, below <see cref="PointCount"/> and at most two slots.</param>
    /// <returns>The normal impulse.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float NormalAt(int index)
    {
        if (index != 0 && index != 1)
        {
            ThrowHelper.ThrowInvalidOperation("Impulse point index is out of range.");
        }

        return index == 0 ? NormalImpulse0 : NormalImpulse1;
    }

    /// <summary>Accumulated combined tangent impulse of contact point <paramref name="index"/>.</summary>
    /// <param name="index">Point index, below <see cref="PointCount"/> and at most two slots.</param>
    /// <returns>The tangent impulse magnitude.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float TangentAt(int index)
    {
        if (index != 0 && index != 1)
        {
            ThrowHelper.ThrowInvalidOperation("Impulse point index is out of range.");
        }

        return index == 0 ? TangentImpulse0 : TangentImpulse1;
    }
}

/// <summary>Lifecycle phase of a contact event.</summary>
public enum ContactEventType : byte
{
    /// <summary>A new overlap appeared this step.</summary>
    Began = 0,

    /// <summary>An overlap persisted from the previous step.</summary>
    Stay = 1,

    /// <summary>A previous overlap is gone.</summary>
    Ended = 2,
}

/// <summary>Snapshot of world population counters.</summary>
/// <param name="BodyCount">Live bodies.</param>
/// <param name="ShapeCount">Live shapes.</param>
/// <param name="JointCount">Live joints.</param>
/// <param name="ContactCount">Tracked contacts after the last step.</param>
/// <param name="SleepingBodyCount">Live dynamic bodies currently asleep.</param>
public readonly record struct WorldStatistics3D(int BodyCount, int ShapeCount, int JointCount, int ContactCount, int SleepingBodyCount);

/// <summary>Closest-point hit: the surface point nearest a query.</summary>
/// <param name="Shape">The shape hit.</param>
/// <param name="Body">The owning body.</param>
/// <param name="Point">Closest surface point in world space.</param>
/// <param name="Distance">Distance from the query point.</param>
public readonly record struct ClosestPointHit3D(ShapeId Shape, BodyId Body, Vec3 Point, float Distance);

/// <summary>
/// Simulation world: owns bodies, shapes and the broadphase tree, and runs
/// the step loop — integrate, sync broadphase, collect pairs, evaluate
/// manifolds with filtering and warm-start carry, solve, sleep. Contacts
/// persist across steps by shape-pair identity; separated pairs drop out.
/// Disposable: tears down the broadphase tree.
/// </summary>
public sealed class World : IDisposable
{
    private const int InitialContactCapacity = 16;
    private const float RelocationWakeMargin = PhysicsConstants.LinearSlop;

    private readonly BodyStore _bodies;
    private readonly ShapeStore _shapes;
    private readonly JointStore _joints;
    private readonly DynamicAabbTree<ShapeId, SurfaceAreaHeuristicStrategy, NullSpatialMetricsSink> _tree;
    private readonly IslandSolver3D<DefaultSleepPolicy3D> _islands = new();
    private Contact3D[] _contacts;
    private Contact3D[] _previous;
    private int _contactCount;
    private int _previousCount;
    private ContactEvent[] _events;
    private int _eventCount;
    private SensorEvent[] _sensorEvents;
    private int _sensorEventCount;
    private ContactImpulseEvent[] _impulseEvents;
    private int _impulseEventCount;
    private BroadPair[] _currentPairs;
    private int _currentPairCount;
    private BroadPair[] _stepPairs;
    private int _stepPairCount;
    private bool _broadphaseSynced;
    private readonly PhysicsJobSystem? _jobs;
    private readonly Solver3DJobState? _contactJobState;
    private readonly JointJobState? _jointJobState;
    private Contact3D[][]? _workerContacts;
    private int[]? _workerContactCounts;
    private BroadPair[][]? _workerPairs;
    private int[]? _workerPairCounts;
    private BvhPairSeed[]? _bvhSeeds;
    private int _bvhSeedCount;

    /// <summary>Configured worker thread count (1 = serial).</summary>
    public int WorkerThreads { get; }
    private CarriedTuning[] _carriedTunings;
    private int _carriedTuningCount;
    private int[] _matchedPrevious;
    private ulong[] _prevHashKeys = [];
    private int[] _prevHashValues = [];
    private int[] _prevHashStamps = [];
    private bool[] _stepPairAlive = [];
    private int _prevHashGeneration;
    private int[] _wakeWorklist = [];
    private int[] _wakeMarks = [];
    private int[] _wakeRowStart = [];
    private int[] _wakeFill = [];
    private int[] _wakeAdjacency = [];
    private int _wakeTop;
    private int _wakePeakTop;
    private int _wakePushes;
    private int _wakeVisits;
    private int _wakeGeneration;
    private int _wakeSlotCapacity;
    private int _disposed;

    /// <summary>Gravity of the world.</summary>
    public Vec3 Gravity { get; set; }

    /// <summary>Velocity sweeps per step.</summary>
    public int VelocityIterations { get; set; }

    /// <summary>Position sweeps per step.</summary>
    public int PositionIterations { get; set; }

    /// <summary>Quiet seconds before a body sleeps.</summary>
    public float TimeToSleep { get; set; }

    /// <summary>Linear speed below which a body counts as quiet.</summary>
    public float LinearSleepTolerance { get; set; }

    /// <summary>Angular speed below which a body counts as quiet.</summary>
    public float AngularSleepTolerance { get; set; }

    /// <summary>Bullet translation covered per CCD substep.</summary>
    public float CcdSweepStep { get; set; }

    /// <summary>CCD substep cap per step.</summary>
    public int MaxCcdSubsteps { get; set; }

    /// <summary>Solver capabilities.</summary>
    public SolverFlags Flags { get; set; }

    /// <summary>Whether each step clears accumulated forces after applying them.</summary>
    public bool AutoClearForces { get; set; }

    /// <summary>Slices the last step actually ran; one when nothing forced a subdivision.</summary>
    internal int LastCcdSlices { get; private set; } = 1;

    /// <summary>Velocity sweeps the last step actually ran, summed over its slices.</summary>
    internal int LastVelocitySweeps { get; private set; }

    /// <summary>Position sweeps the last step actually ran, summed over its slices.</summary>
    internal int LastPositionSweeps { get; private set; }

    /// <summary>Creates a world with default tuning.</summary>
    public World()
        : this(new WorldDef())
    {
    }

    /// <summary>Creates a world with fresh stores and the given tuning.</summary>
    public World(in WorldDef definition)
    {
        Gravity = definition.Gravity;
        VelocityIterations = definition.VelocityIterations;
        PositionIterations = definition.PositionIterations;
        TimeToSleep = definition.TimeToSleep;
        LinearSleepTolerance = definition.LinearSleepTolerance;
        AngularSleepTolerance = definition.AngularSleepTolerance;
        CcdSweepStep = definition.CcdSweepStep;
        MaxCcdSubsteps = definition.MaxCcdSubsteps;
        Flags = definition.Flags;
        AutoClearForces = definition.AutoClearForces;
        WorkerThreads = definition.WorkerThreads;
        if (WorkerThreads > 1)
        {
            _jobs = new PhysicsJobSystem(WorkerThreads);
            _contactJobState = new Solver3DJobState();
            _jointJobState = new JointJobState();
        }
        _bodies = new BodyStore();
        _shapes = new ShapeStore();
        _joints = new JointStore();
        _tree = new DynamicAabbTree<ShapeId, SurfaceAreaHeuristicStrategy, NullSpatialMetricsSink>(definition.BroadphaseOptions);
        _contacts = new Contact3D[InitialContactCapacity];
        _previous = new Contact3D[InitialContactCapacity];
        _contactCount = 0;
        _previousCount = 0;
        _events = new ContactEvent[InitialContactCapacity];
        _eventCount = 0;
        _sensorEvents = new SensorEvent[InitialContactCapacity];
        _sensorEventCount = 0;
        _impulseEvents = new ContactImpulseEvent[InitialContactCapacity];
        _impulseEventCount = 0;
        _currentPairs = new BroadPair[InitialContactCapacity];
        _currentPairCount = 0;
        _stepPairs = new BroadPair[InitialContactCapacity];
        _stepPairCount = 0;
        _carriedTunings = new CarriedTuning[InitialContactCapacity];
        _carriedTuningCount = 0;
        _matchedPrevious = new int[InitialContactCapacity];
        _disposed = 0;
    }

    /// <summary>Body registry; create and drive bodies through it.</summary>
    public BodyStore Bodies
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _bodies;
    }

    /// <summary>Shape registry; attach colliders through it.</summary>
    public ShapeStore Shapes
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _shapes;
    }

    /// <summary>Joint registry; constrain bodies through it.</summary>
    public JointStore Joints
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _joints;
    }

    /// <summary>Island solver diagnostics: completed passes and rested bodies.</summary>
    public IslandMetrics3D IslandMetrics
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _islands.Metrics;
    }

    /// <summary>Broadphase tree; the world keeps it in sync every step.</summary>
    public DynamicAabbTree<ShapeId, SurfaceAreaHeuristicStrategy, NullSpatialMetricsSink> Broadphase
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _tree;
    }

    /// <summary>Live contacts after the last step.</summary>
    public int ContactCount
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _contactCount;
    }

    /// <summary>Reads a tracked contact by index.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Contact3D GetContact(int index) => _contacts[index];

    /// <summary>Pair events raised by the last step.</summary>
    public int ContactEventCount
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _eventCount;
    }

    /// <summary>Reads a pair event by index.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContactEvent GetContactEvent(int index) => _events[index];

    /// <summary>Trigger events raised by the last step.</summary>
    public int SensorEventCount
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _sensorEventCount;
    }

    /// <summary>Reads a trigger event by index.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SensorEvent GetSensorEvent(int index) => _sensorEvents[index];

    /// <summary>Post-solve impulse notices raised by the last step.</summary>
    public int ContactImpulseEventCount
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _impulseEventCount;
    }

    /// <summary>Reads a post-solve impulse notice by index.</summary>
    public ContactImpulseEvent GetContactImpulseEvent(int index)
    {
        if ((uint)index >= (uint)_impulseEventCount)
        {
            ThrowHelper.ThrowInvalidOperation("Impulse event index is out of range.");
        }

        return _impulseEvents[index];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private bool IsShapeQueryable(ref ShapeRecord record, in QueryFilter filter)
    {
        if (!QueryFilter.Matches(in record.Filter, in filter))
        {
            return false;
        }

        return _bodies.IsEnabled(record.Body);
    }

    /// <summary>Casts a ray against filtered shapes; hits sort by ascending distance.</summary>
    /// <param name="ray">The ray.</param>
    /// <param name="maxDistance">The furthest hit kept.</param>
    /// <param name="hits">The destination; truncated when full.</param>
    /// <param name="filter">Query pruning; unset fields accept everything.</param>
    /// <returns>The hits written.</returns>
    public int Raycast(in Ray3D ray, float maxDistance, Span<RaycastHit3D> hits, in QueryFilter filter = default)
    {
        ThrowIfDisposed();

        Span<RayHit> candidates = stackalloc RayHit[128];
        int candidateCount = Math.Min(_tree.RayCast(in ray, candidates, maxDistance), candidates.Length);

        int written = 0;
        for (int i = 0; i < candidateCount; i++)
        {
            ShapeId shapeId = _tree.GetUserData(candidates[i].ItemId);
            if (!_shapes.IsValid(shapeId))
            {
                continue;
            }

            ref ShapeRecord record = ref _shapes.Record(shapeId);
            if (!IsShapeQueryable(ref record, in filter))
            {
                continue;
            }

            bool struck;
            float distance;
            Vec3 normal;
            if (record.Kind == ColliderKind.Sphere)
            {
                Sphere3 world = _shapes.GetWorldSphere(shapeId);
                struck = ShapeRaycast3D.RaySphere(in ray, maxDistance, in world, out distance, out normal);
            }
            else if (record.Kind == ColliderKind.Capsule)
            {
                Capsule3 world = _shapes.GetWorldCapsule(shapeId);
                struck = ShapeRaycast3D.RayCapsule(in ray, maxDistance, in world, out distance, out normal);
            }
            else if (record.Kind == ColliderKind.Mesh)
            {
                Mesh3D local = _shapes.GetMesh(shapeId);
                RigidTransform3D frame = _shapes.GetWorldFrame(shapeId);
                struck = ShapeRaycast3D.RayMesh(in ray, maxDistance, in local, frame, out distance, out normal);
            }
            else if (record.Kind == ColliderKind.Hull)
            {
                Hull3D local = _shapes.GetHull(shapeId);
                RigidTransform3D frame = _shapes.GetWorldFrame(shapeId);
                var world = new OrientedShape<Hull3D>(local, frame);
                struck = ShapeRaycast3D.RaySupport(in ray, maxDistance, in world, out distance, out normal);
            }
            else if (record.Kind == ColliderKind.Heightfield)
            {
                Heightfield3D local = _shapes.GetHeightfield(shapeId);
                RigidTransform3D frame = _shapes.GetWorldFrame(shapeId);
                var world = new OrientedShape<Heightfield3D>(local, frame);
                struck = ShapeRaycast3D.RaySupport(in ray, maxDistance, in world, out distance, out normal);
            }
            else if (record.Kind == ColliderKind.Cylinder)
            {
                Cylinder3 local = _shapes.GetCylinder(shapeId);
                RigidTransform3D frame = _shapes.GetWorldFrame(shapeId);
                var world = new OrientedShape<Cylinder3>(local, frame);
                struck = ShapeRaycast3D.RaySupport(in ray, maxDistance, in world, out distance, out normal);
            }
            else if (record.Kind == ColliderKind.Cone)
            {
                Cone3 local = _shapes.GetCone(shapeId);
                RigidTransform3D frame = _shapes.GetWorldFrame(shapeId);
                var world = new OrientedShape<Cone3>(local, frame);
                struck = ShapeRaycast3D.RaySupport(in ray, maxDistance, in world, out distance, out normal);
            }
            else
            {
                Box3 local = record.LocalBox;
                RigidTransform3D frame = _shapes.GetWorldFrame(shapeId);
                var world = new Box3(frame.TransformPoint(local.Center), local.HalfExtents);
                struck = ShapeRaycast3D.RayBox(in ray, maxDistance, in world, frame, out distance, out normal);
            }

            if (!struck)
            {
                continue;
            }

            var hit = new RaycastHit3D(shapeId, record.Body, ray.Origin + (ray.Direction * distance), normal, distance);
            if (written == hits.Length)
            {
                if (hits.Length == 0 || distance >= hits[written - 1].Distance)
                {
                    continue;
                }

                written--;
            }

            int slot = written;
            while (slot > 0 && hits[slot - 1].Distance > distance)
            {
                hits[slot] = hits[slot - 1];
                slot--;
            }

            hits[slot] = hit;
            written++;
        }

        return written;
    }

    /// <summary>Collects the filtered shapes overlapping a volume; ids sort ascending.</summary>
    /// <param name="box">The query volume.</param>
    /// <param name="results">The destination; truncated when full.</param>
    /// <param name="filter">Query pruning; unset fields accept everything.</param>
    /// <returns>The shapes written.</returns>
    public int OverlapAabb(in Aabb3D box, Span<ShapeId> results, in QueryFilter filter = default)
    {
        ThrowIfDisposed();

        Span<SpatialItemId> candidates = stackalloc SpatialItemId[128];
        int candidateCount = Math.Min(_tree.QueryOverlaps(in box, candidates), candidates.Length);

        int written = 0;
        for (int i = 0; i < candidateCount; i++)
        {
            ShapeId shapeId = _tree.GetUserData(candidates[i]);
            if (!_shapes.IsValid(shapeId))
            {
                continue;
            }

            ref ShapeRecord record = ref _shapes.Record(shapeId);
            if (!IsShapeQueryable(ref record, in filter))
            {
                continue;
            }

            if (written == results.Length)
            {
                if (results.Length == 0 || shapeId > results[written - 1])
                {
                    continue;
                }

                written--;
            }

            int slot = written;
            while (slot > 0 && results[slot - 1] > shapeId)
            {
                results[slot] = results[slot - 1];
                slot--;
            }

            results[slot] = shapeId;
            written++;
        }

        return written;
    }

    /// <summary>Casts a ray and returns only the closest filtered hit.</summary>
    /// <param name="ray">The ray.</param>
    /// <param name="maxDistance">The furthest hit kept.</param>
    /// <param name="hit">The closest hit when one exists.</param>
    /// <param name="filter">Query pruning; unset fields accept everything.</param>
    /// <returns><see langword="true"/> when anything was hit.</returns>
    public bool RaycastClosest(in Ray3D ray, float maxDistance, out RaycastHit3D hit, in QueryFilter filter = default)
    {
        Span<RaycastHit3D> buffer = stackalloc RaycastHit3D[128];
        if (Raycast(in ray, maxDistance, buffer, in filter) == 0)
        {
            hit = default;
            return false;
        }

        hit = buffer[0];
        return true;
    }

    /// <summary>Finds the filtered surface points nearest a query; hits sort by ascending distance.</summary>
    /// <param name="point">The query point.</param>
    /// <param name="maxDistance">The furthest surface kept.</param>
    /// <param name="hits">The destination; truncated when full.</param>
    /// <param name="filter">Query pruning; unset fields accept everything.</param>
    /// <returns>The hits written.</returns>
    public int QueryPoint(Vec3 point, float maxDistance, Span<ClosestPointHit3D> hits, in QueryFilter filter = default)
    {
        ThrowIfDisposed();

        if (!(maxDistance >= 0.0f) || float.IsNaN(maxDistance))
        {
            ThrowHelper.ThrowInvalidOperation("Query distance must not be negative.");
        }

        var margin = new Vec3(maxDistance, maxDistance, maxDistance);
        var volume = new Aabb3D(point - margin, point + margin);

        Span<SpatialItemId> candidates = stackalloc SpatialItemId[128];
        int candidateCount = Math.Min(_tree.QueryOverlaps(volume, candidates), candidates.Length);

        var probe = new Sphere3(point, 0.0f);
        int written = 0;
        for (int i = 0; i < candidateCount; i++)
        {
            ShapeId shapeId = _tree.GetUserData(candidates[i]);
            if (!_shapes.IsValid(shapeId))
            {
                continue;
            }

            ref ShapeRecord record = ref _shapes.Record(shapeId);
            if (!IsShapeQueryable(ref record, in filter))
            {
                continue;
            }

            AnyCollider collider = AnyCollider.FromRecord(in _shapes.Record(shapeId), _shapes.GetWorldFrame(shapeId));
            bool separated = Gjk3D.ComputeDistance(probe, collider, out float distance, out _, out Vec3 surface);
            Vec3 hitPoint;
            float hitDistance;
            if (!separated)
            {
                hitPoint = point;
                hitDistance = 0.0f;
            }
            else
            {
                if (distance > maxDistance)
                {
                    continue;
                }

                hitPoint = surface;
                hitDistance = distance;
            }

            var found = new ClosestPointHit3D(shapeId, _shapes.GetBody(shapeId), hitPoint, hitDistance);
            if (written == hits.Length)
            {
                if (hits.Length == 0 || distance >= hits[written - 1].Distance)
                {
                    continue;
                }

                written--;
            }

            int slot = written;
            while (slot > 0 && hits[slot - 1].Distance > distance)
            {
                hits[slot] = hits[slot - 1];
                slot--;
            }

            hits[slot] = found;
            written++;
        }

        return written;
    }

    /// <summary>Rebases the world by an offset for floating-origin rendering; exact translation.</summary>
    /// <param name="offset">Subtracted from every body position.</param>
    public void ShiftOrigin(Vec3 offset)
    {
        ThrowIfDisposed();

        for (int slot = 0; slot < _bodies.SlotCapacity; slot++)
        {
            if (!_bodies.IsSlotLive(slot))
            {
                continue;
            }

            BodyId bodyId = BodyId.FromIndex(slot);
            ref BodyState body = ref _bodies.Slot(bodyId);
            body.Position -= offset;
            _shapes.SyncBody(_bodies, _tree, bodyId);
        }
    }

    /// <summary>Rebuilds a body's mass properties from its attached shapes, shifting the frame so the world center of mass stays put.</summary>
    /// <param name="bodyId">The body to recompute.</param>
    public void ResetMassData(BodyId bodyId)
    {
        ThrowIfDisposed();

        ref BodyState body = ref _bodies.Slot(bodyId);
        Vec3 previousCenter = body.Position + (body.Rotation * body.LocalCenter);
        _shapes.RecalculateMass(_bodies, bodyId);
        body.Position += previousCenter - (body.Position + (body.Rotation * body.LocalCenter));
        _shapes.SyncBody(_bodies, _tree, bodyId);
    }

    /// <summary>Zeroes accumulated forces and torques on every body.</summary>
    public void ClearForces()
    {
        ThrowIfDisposed();

        _bodies.ClearForces();
    }

    /// <summary>Wakes every live dynamic body.</summary>
    public void WakeAllBodies()
    {
        ThrowIfDisposed();

        _bodies.WakeAllBodies();
    }

    /// <summary>Reads population counters for diagnostics.</summary>
    public WorldStatistics3D GetStatistics()
    {
        ThrowIfDisposed();

        int sleeping = 0;
        for (int slot = 0; slot < _bodies.SlotCapacity; slot++)
        {
            if (!_bodies.IsSlotLive(slot))
            {
                continue;
            }

            BodyId bodyId = BodyId.FromIndex(slot);
            if (_bodies.GetType(bodyId) == BodyType.Dynamic && _bodies.IsSleeping(bodyId))
            {
                sleeping++;
            }
        }

        return new WorldStatistics3D(_bodies.Count, _shapes.Count, _joints.Count, _contactCount, sleeping);
    }

    /// <summary>Walks the reference graph and reports whether every shape, joint and contact names live entities.</summary>
    public bool Validate()
    {
        ThrowIfDisposed();

        for (int slot = 0; slot < _bodies.SlotCapacity; slot++)
        {
            if (!_bodies.IsSlotLive(slot))
            {
                continue;
            }

            ref BodyState body = ref _bodies.Slot(BodyId.FromIndex(slot));
            int current = body.FirstShape;
            while (current != -1)
            {
                ShapeId shapeId = ShapeId.FromIndex(current);
                if (!_shapes.IsValid(shapeId) || _shapes.GetBody(shapeId) != BodyId.FromIndex(slot))
                {
                    return false;
                }

                current = _shapes.Record(shapeId).NextShape;
            }
        }

        for (int slot = 0; slot < _joints.HingeCapacity; slot++)
        {
            ref HingeJointData hinge = ref _joints.Hinge(slot);
            if (hinge.Live && (!_bodies.IsValid(hinge.BodyA) || !_bodies.IsValid(hinge.BodyB)))
            {
                return false;
            }
        }

        for (int slot = 0; slot < _joints.PrismaticCapacity; slot++)
        {
            ref PrismaticJointData prismatic = ref _joints.Prismatic(slot);
            if (prismatic.Live && (!_bodies.IsValid(prismatic.BodyA) || !_bodies.IsValid(prismatic.BodyB)))
            {
                return false;
            }
        }

        for (int i = 0; i < _contactCount; i++)
        {
            if (!_bodies.IsValid(_contacts[i].BodyA) || !_bodies.IsValid(_contacts[i].BodyB)
                || !_shapes.IsValid(_contacts[i].ShapeA) || !_shapes.IsValid(_contacts[i].ShapeB))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Advances the simulation by <paramref name="dt"/> seconds; the built-in sink records post-solve impulse notices on the last slice.</summary>
    public void Step(float dt)
    {
        ThrowIfDisposed();

        if (!(dt > 0.0f) || float.IsNaN(dt))
        {
            ThrowHelper.ThrowInvalidOperation("Time step must be positive.");
        }

        int slices = CcdSliceCount(dt);
        float h = dt / slices;
        LastCcdSlices = slices;
        LastVelocitySweeps = 0;
        LastPositionSweeps = 0;

        _eventCount = 0;
        _sensorEventCount = 0;
        _impulseEventCount = 0;
        SnapshotStepPairs();

        bool sweptCcd = slices > 1 && (Flags & SolverFlags.SubStepping) == 0;
        for (int slice = 0; slice < slices; slice++)
        {
            StepSlice(h, dt, slice, slices, sweptCcd, emitImpulseNotices: slice == slices - 1);
        }

        UpdateIslands(dt);
        PublishContactEvents();
    }

    /// <summary>
    /// Advances the world like <see cref="Step(float)"/> and emits the pre-solve
    /// and post-solve callback points through <paramref name="handler"/>; the
    /// callbacks fire once per step (pre-solve at the first CCD slice's constraint
    /// init, post-solve after the last slice's velocity sweeps). Static-abstract
    /// dispatch: no delegates, no boxing, no allocation.
    /// </summary>
    /// <param name="dt">Time advance; strictly positive.</param>
    /// <param name="handler">Callback surface; see <see cref="IContactSolverCallbacks{TContact, TManifold, TContext}"/>.</param>
    /// <param name="context">Caller state the handler may read and write.</param>
    /// <typeparam name="THandler">Callback surface type; static-abstract dispatch.</typeparam>
    /// <typeparam name="TContext">Caller state; may be a <see langword="ref"/> struct.</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Step<THandler, TContext>(float dt, THandler handler, ref TContext context)
        where THandler : IContactSolverCallbacks<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        ThrowIfDisposed();

        if (!(dt > 0.0f) || float.IsNaN(dt))
        {
            ThrowHelper.ThrowInvalidOperation("Time step must be positive.");
        }

        int slices = CcdSliceCount(dt);
        float h = dt / slices;
        LastCcdSlices = slices;
        LastVelocitySweeps = 0;
        LastPositionSweeps = 0;

        _eventCount = 0;
        _sensorEventCount = 0;
        _impulseEventCount = 0;
        _carriedTuningCount = 0;
        SnapshotStepPairs();

        bool sweptCcd = slices > 1 && (Flags & SolverFlags.SubStepping) == 0;
        for (int slice = 0; slice < slices; slice++)
        {
            StepSliceCallback(h, dt, slice, slices, sweptCcd, slice == 0, slice == slices - 1, handler, ref context);
        }

        UpdateIslands(dt);
        PublishContactEvents();
    }

    /// <summary>
    /// Destroys a body and its shapes, pulling each shape from the
    /// broadphase and dropping tracked pairs that named them. Destroying
    /// bodies through the raw store orphans tree items; prefer this path.
    /// </summary>
    public void DestroyBody(BodyId bodyId)
    {
        ThrowIfDisposed();

        _joints.DestroyJointsOfBody(bodyId);

        ref BodyState body = ref _bodies.Slot(bodyId);
        int current = body.FirstShape;
        while (current != -1)
        {
            ShapeId shapeId = ShapeId.FromIndex(current);
            int next = _shapes.Record(shapeId).NextShape;
            _shapes.Detach(_bodies, _tree, shapeId);
            current = next;
        }

        int kept = 0;
        for (int i = 0; i < _contactCount; i++)
        {
            if (_contacts[i].BodyA != bodyId && _contacts[i].BodyB != bodyId)
            {
                _contacts[kept++] = _contacts[i];
            }
        }

        _contactCount = kept;
        _bodies.Destroy(bodyId);
    }

    /// <summary>Tears down the broadphase tree; the world is unusable afterwards.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _tree.Dispose();
        _jobs?.Dispose();
    }

    /// <summary>Canonical shape pair, ordered by raw identity.</summary>
    private readonly record struct BroadPair(ShapeId First, ShapeId Second);

    /// <summary>A shape pair and the pair tuning the step's single pre-solve callback left behind.</summary>
    private readonly record struct CarriedTuning(ShapeId ShapeA, ShapeId ShapeB, ContactTuning Tuning);

    /// <summary>Collects broadphase pairs into the world's pair buffer.</summary>
    private struct PairCollector : IPairVisitor<ShapeId, World>
    {
        public bool OnPair(SpatialItemId idA, ShapeId dataA, SpatialItemId idB, ShapeId dataB, ref World context)
        {
            ShapeId first = dataA.RawValue <= dataB.RawValue ? dataA : dataB;
            ShapeId second = dataA.RawValue <= dataB.RawValue ? dataB : dataA;

            if (context._currentPairCount >= context._currentPairs.Length)
            {
                Array.Resize(ref context._currentPairs, context._currentPairs.Length * 2);
            }

            context._currentPairs[context._currentPairCount++] = new BroadPair(first, second);
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void StepSlice(float h, float fullDt, int slice, int slices, bool sweptCcd, bool emitImpulseNotices)
    {
        int velocitySweeps = SweepBudget(VelocityIterations, slice, slices);
        int positionSweeps = SweepBudget(PositionIterations, slice, slices);
        bool solveVelocities = (Flags & SolverFlags.VelocityConstraints) != 0;
        bool pushPositions = (Flags & SolverFlags.PositionCorrection) != 0;

        DrainWakeTriggers();
        if (WorkerThreads > 1 && _bodies.Count >= 256)
        {
            _bodies.IntegrateVelocitiesParallel(h, Gravity, AutoClearForces, WorkerThreads);
        }
        else
        {
            _bodies.IntegrateVelocities(h, Gravity, AutoClearForces);
        }
        bool syncBroadphase = !sweptCcd && slice == 0 && (!_broadphaseSynced || _bodies.HasExternalDynamicMove);
        CollectSliceContacts(syncBroadphase, sweptCcd, slice, fullDt);

        Span<Contact3D> span = _contacts.AsSpan(0, _contactCount);
        if (solveVelocities)
        {
            ContactSolver.InitVelocityConstraints(_bodies, _shapes, span);
            LastVelocitySweeps += velocitySweeps;
            ContactSolver.SolveVelocityPass(_bodies, _shapes, span, velocitySweeps, _jobs, _contactJobState);
        }

        if (_joints.Count > 0)
        {
            JointSolver.SolveSpringPass(_bodies, _joints, h);
            JointSolver.SolveVelocity(_bodies, _joints, h, velocitySweeps, _jobs, _jointJobState);
        }

        if (emitImpulseNotices)
        {
            NoSolveState unusedState;
            ImpulseNoticeContext notices = new(this);
            ContactSolver.ReportPostSolve(span, ref notices, ref unusedState);
        }

        IntegrateSlicePositions(h, slices);

        if (pushPositions)
        {
            LastPositionSweeps += positionSweeps;
            ContactSolver.SolvePositions(_bodies, span, positionSweeps);
        }

        if (_joints.Count > 0)
        {
            JointSolver.SolvePositionPass(_bodies, _joints);
        }

        if (!sweptCcd || slice == slices - 1)
        {
            SyncAwakeBodies();
            _broadphaseSynced = true;
        }
    }

    /// <summary>
    /// Sweeps one pass may run so that a step spends its configured budget once
    /// however many slices it split into: every slice gets the same share and
    /// the remainder goes to the leading slices, so the allotments sum to
    /// <paramref name="iterations"/> exactly.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SweepBudget(int iterations, int slice, int slices)
    {
        if (slices <= 1)
        {
            return iterations;
        }

        int share = iterations / slices;
        return share + (slice < (iterations - (share * slices)) ? 1 : 0);
    }

    /// <summary>
    /// Integrates one slice inside the translation and rotation budget the step
    /// owns, then drains the relocations that integration produced while the
    /// broadphase still holds the pre-move bounds.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void IntegrateSlicePositions(float h, int slices)
    {
        if (WorkerThreads > 1 && _bodies.Count >= 256)
        {
            _bodies.IntegratePositionsParallel(
                h,
                PhysicsConstants.MaxTranslation / slices,
                PhysicsConstants.MaxRotation / slices,
                WorkerThreads);
        }
        else
        {
            _bodies.IntegratePositions(
                h,
                PhysicsConstants.MaxTranslation / slices,
                PhysicsConstants.MaxRotation / slices);
        }

        DrainWakeTriggers();
    }

    /// <summary>
    /// Refreshes the broadphase, rebuilds this slice's contact set from the
    /// live pairs and carries identity across: a pair that survived from the
    /// previous slice keeps its impulses unless
    /// <see cref="SolverFlags.WarmStarting"/> is clear, and a pair that lost its
    /// manifold but stayed inside the break band is carried on as a persisted
    /// witness of the same touch.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void CollectSliceContacts(bool syncBroadphase, bool sweptCcd, int slice, float fullDt)
    {
        bool useCachedSweptPairs = sweptCcd && slice > 0;
        if (useCachedSweptPairs)
        {
            for (int i = 0; i < _currentPairCount; i++)
            {
                BroadPair pair = _currentPairs[i];
                _shapes.RefreshShape(_bodies, pair.First);
                _shapes.RefreshShape(_bodies, pair.Second);
            }

            if (_previousCount > 0)
            {
                float remainingDt = fullDt * (1.0f - ((float)slice / Math.Max(1, LastCcdSlices)));
                RequeryBouncedBodies(remainingDt);
            }
        }
        else
        {
            if (sweptCcd)
            {
                SyncSweptAwakeBodies(fullDt);
                _bodies.HasExternalDynamicMove = false;
            }
            else if (syncBroadphase)
            {
                SyncAwakeBodies();
                _bodies.HasExternalDynamicMove = false;
            }
        }

        Contact3D[] built = _previous;
        _previous = _contacts;
        _previousCount = _contactCount;
        _contacts = built;
        _contactCount = 0;

        if (!useCachedSweptPairs)
        {
            _currentPairCount = 0;
            var collector = new PairCollector();
            World self = this;
            _tree.FindPairs(ref collector, ref self);
        }

        if (WorkerThreads > 1 && _currentPairCount >= 256)
        {
            CollectContactsParallel();
        }
        else
        {
            for (int i = 0; i < _currentPairCount; i++)
            {
                BroadPair pair = _currentPairs[i];
                if (TryBuildContact(pair.First, pair.Second, out Contact3D contact))
                {
                    AddContact(contact);
                }
            }
        }

        bool carryImpulses = (Flags & SolverFlags.WarmStarting) != 0;
        if (_matchedPrevious.Length < _previousCount)
        {
            Array.Resize(ref _matchedPrevious, Math.Max(_previousCount, _contacts.Length));
        }

        Array.Clear(_matchedPrevious, 0, _previousCount);
        bool hasPrevious = _previousCount > 0;
        if (hasPrevious)
        {
            PreparePreviousHashTable(_previousCount);
            for (int j = 0; j < _previousCount; j++)
            {
                InsertPreviousHash(PackPairKey(_previous[j].ShapeA, _previous[j].ShapeB), j);
            }
        }

        BeginWakePropagation();
        for (int i = 0; i < _contactCount; i++)
        {
            int match = hasPrevious ? FindPreviousHash(PackPairKey(_contacts[i].ShapeA, _contacts[i].ShapeB)) : -1;
            if (match < 0)
            {
                WakePair(_contacts[i].BodyA, _contacts[i].BodyB);
                continue;
            }

            _matchedPrevious[match] = 1;
            if (carryImpulses)
            {
                WarmStart(ref _contacts[i], in _previous[match]);
            }
        }

        PropagateWakes();
        PersistBrokenPairs();
    }

    /// <summary>
    /// Re-tracks the solid pairs this slice lost while the distance query still
    /// calls them touching, or measures a gap no wider than
    /// <see cref="PhysicsConstants.ContactBreakThreshold"/>; a query that returns
    /// no verdict lets the pair break. Without the band a pair dies at the first
    /// metre of daylight, so a body crossing it pays an Ended/Began pair, loses
    /// its identity in the event stream and is woken as if it were new. A
    /// persisted pair keeps that identity and carries no points: nothing that is
    /// not touching may push.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PersistBrokenPairs()
    {
        for (int j = 0; j < _previousCount; j++)
        {
            Contact3D carried = _previous[j];
            if (carried.IsSensor || _matchedPrevious[j] != 0)
            {
                continue;
            }

            if (!_shapes.IsValid(carried.ShapeA) || !_shapes.IsValid(carried.ShapeB))
            {
                continue;
            }

            ref ShapeRecord recordA = ref _shapes.Record(carried.ShapeA);
            ref ShapeRecord recordB = ref _shapes.Record(carried.ShapeB);
            if (recordA.Body == recordB.Body)
            {
                continue;
            }

            ref BodyState stateA = ref _bodies.Slot(recordA.Body);
            ref BodyState stateB = ref _bodies.Slot(recordB.Body);
            if ((stateA.Type == BodyType.Static && stateB.Type == BodyType.Static) ||
                (stateA.Flags & BodyFlags.Active) == 0 || (stateB.Flags & BodyFlags.Active) == 0)
            {
                continue;
            }

            if (!CollisionFilter.ShouldCollide(in recordA.Filter, in recordB.Filter))
            {
                continue;
            }

            if (OutsideBand(_shapes.GetWorldAabb(carried.ShapeA), _shapes.GetWorldAabb(carried.ShapeB)))
            {
                continue;
            }

            AnyCollider colliderA = AnyCollider.FromRecord(in recordA, _shapes.GetWorldFrame(carried.ShapeA));
            AnyCollider colliderB = AnyCollider.FromRecord(in recordB, _shapes.GetWorldFrame(carried.ShapeB));
            GjkResult probe = Gjk3D.ComputeDistance<AnyCollider, AnyCollider, StandardGjkPolicy, NullGjkObserver>(
                colliderA, colliderB);
            if (probe.Status != GjkStatus.Disjoint && probe.Status != GjkStatus.TouchingOrOverlapping)
            {
                continue;
            }

            float gap = probe.Status == GjkStatus.Disjoint ? probe.Distance.Value.Value : 0.0f;
            if (gap > PhysicsConstants.ContactBreakThreshold)
            {
                continue;
            }

            AddContact(Persisted(carried));
        }
    }

    /// <summary>Rebuilds a lost contact as its band survivor: the pair, without its points.</summary>
    private static Contact3D Persisted(in Contact3D carried)
    {
        Manifold3D manifold = carried.Manifold;
        manifold.Count = 0;
        return new Contact3D
        {
            BodyA = carried.BodyA,
            BodyB = carried.BodyB,
            ShapeA = carried.ShapeA,
            ShapeB = carried.ShapeB,
            IsSensor = false,
            Manifold = manifold,
        };
    }

    /// <summary>
    /// Whether the two cached boxes are already further apart than the break
    /// band. The box gap is a floor on the shape distance, so a pair failing it
    /// never needs the distance query at all.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool OutsideBand(in Aabb3D boxA, in Aabb3D boxB)
    {
        const float BandSquared = PhysicsConstants.ContactBreakThreshold * PhysicsConstants.ContactBreakThreshold;
        float x = MathF.Max(MathF.Max(boxA.Min.X - boxB.Max.X, boxB.Min.X - boxA.Max.X), 0.0f);
        float y = MathF.Max(MathF.Max(boxA.Min.Y - boxB.Max.Y, boxB.Min.Y - boxA.Max.Y), 0.0f);
        float z = MathF.Max(MathF.Max(boxA.Min.Z - boxB.Max.Z, boxB.Min.Z - boxA.Max.Z), 0.0f);
        return (x * x) + (y * y) + (z * z) > BandSquared;
    }

    private struct WorkerPairCollector : IPairVisitor<ShapeId, WorkerPairContext>
    {
        public bool OnPair(SpatialItemId idA, ShapeId dataA, SpatialItemId idB, ShapeId dataB, ref WorkerPairContext context)
        {
            ShapeId first = dataA.RawValue <= dataB.RawValue ? dataA : dataB;
            ShapeId second = dataA.RawValue <= dataB.RawValue ? dataB : dataA;
            if (context.Count >= context.Buffer.Length)
            {
                Array.Resize(ref context.Buffer, context.Buffer.Length * 2);
            }

            context.Buffer[context.Count++] = new BroadPair(first, second);
            return true;
        }
    }

    private struct WorkerPairContext
    {
        public BroadPair[] Buffer;
        public int Count;
    }

    // Deliberately not wired into the step yet: seed-partitioned pair order
    // differs from the serial traversal order, which would change contact
    // accumulation order (and fingerprints versus the C++ WASM reference in
    // web/packages/physics-3d-wasm). Wiring it requires a canonical pair-order
    // decision plus a serial-vs-parallel bit-parity test first.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe void FindPairsParallel()
    {
        _bvhSeeds ??= new BvhPairSeed[128];
        var rootCollector = new PairCollector();
        World self = this;
        int seedCount = _tree.ExpandPairSeeds(_bvhSeeds, 128, ref rootCollector, ref self);
        if (seedCount == 0)
        {
            return;
        }

        _bvhSeedCount = seedCount;
        int workers = _jobs!.WorkerCount;
        if (_workerPairs is null || _workerPairs.Length < workers)
        {
            _workerPairs = new BroadPair[workers][];
            _workerPairCounts = new int[workers];
            for (int w = 0; w < workers; w++)
            {
                _workerPairs[w] = new BroadPair[InitialContactCapacity];
            }
        }

        _jobs.Dispatch(&FindPairsWorker, this);

        for (int w = 0; w < workers; w++)
        {
            int c = _workerPairCounts![w];
            if (c > 0)
            {
                if (_currentPairCount + c > _currentPairs.Length)
                {
                    Array.Resize(ref _currentPairs, Math.Max(_currentPairs.Length * 2, _currentPairCount + c));
                }

                Array.Copy(_workerPairs[w], 0, _currentPairs, _currentPairCount, c);
                _currentPairCount += c;
            }
        }
    }

    private static void FindPairsWorker(object? state, int workerIndex, int workerCount)
    {
        var world = (World)state!;
        int seedCount = world._bvhSeedCount;
        int start = (int)((long)workerIndex * seedCount / workerCount);
        int end = (int)((long)(workerIndex + 1) * seedCount / workerCount);

        var ctx = new WorkerPairContext
        {
            Buffer = world._workerPairs![workerIndex],
            Count = 0,
        };
        var collector = new WorkerPairCollector();
        var seeds = world._bvhSeeds!;

        for (int i = start; i < end; i++)
        {
            world._tree.VisitPairSeed(seeds[i], ref collector, ref ctx);
        }

        world._workerPairs[workerIndex] = ctx.Buffer;
        world._workerPairCounts![workerIndex] = ctx.Count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CollectContactsParallel()
    {
        int workers = Math.Min(_jobs!.WorkerCount, Math.Max(1, _currentPairCount / 64));
        if (_workerContacts is null || _workerContacts.Length < workers)
        {
            _workerContacts = new Contact3D[workers][];
            _workerContactCounts = new int[workers];
            for (int w = 0; w < workers; w++)
            {
                _workerContacts[w] = new Contact3D[InitialContactCapacity];
            }
        }

        Contact3D[][] workerBuffers = _workerContacts;
        int[] workerCounts = _workerContactCounts!;
        int pairCount = _currentPairCount;
        System.Threading.Tasks.Parallel.For(0, workers, w =>
        {
            int start = (int)((long)w * pairCount / workers);
            int end = (int)((long)(w + 1) * pairCount / workers);
            Contact3D[] local = workerBuffers[w];
            int localCount = 0;
            for (int i = start; i < end; i++)
            {
                BroadPair pair = _currentPairs[i];
                if (TryBuildContact(pair.First, pair.Second, out Contact3D contact))
                {
                    if (localCount >= local.Length)
                    {
                        Array.Resize(ref local, local.Length * 2);
                        workerBuffers[w] = local;
                    }

                    local[localCount++] = contact;
                }
            }

            workerCounts[w] = localCount;
        });

        for (int w = 0; w < workers; w++)
        {
            int c = workerCounts[w];
            if (c > 0)
            {
                if (_contactCount + c > _contacts.Length)
                {
                    Array.Resize(ref _contacts, Math.Max(_contacts.Length * 2, _contactCount + c));
                }

                Array.Copy(workerBuffers[w], 0, _contacts, _contactCount, c);
                _contactCount += c;
            }
        }
    }

    /// <summary>Appends a contact to the slice's set, growing the buffer on demand.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddContact(in Contact3D contact)
    {
        if (_contactCount >= _contacts.Length)
        {
            Array.Resize(ref _contacts, _contacts.Length * 2);
        }

        _contacts[_contactCount++] = contact;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong PackPairKey(ShapeId shapeA, ShapeId shapeB) =>
        ((ulong)shapeA.RawValue << 32) | shapeB.RawValue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int HashPairKey(ulong key)
    {
        ulong x = (key ^ (key >> 30)) * 0xbf58476d1ce4e5b9UL;
        return (int)(uint)(x >> 32);
    }

    private void PreparePreviousHashTable(int entryCount)
    {
        int minCapacity = Math.Max(16, entryCount * 2);
        if (_prevHashKeys.Length < minCapacity)
        {
            int capacity = Math.Max(16, _prevHashKeys.Length == 0 ? 16 : _prevHashKeys.Length);
            while (capacity < minCapacity)
            {
                capacity *= 2;
            }

            _prevHashKeys = new ulong[capacity];
            _prevHashValues = new int[capacity];
            _prevHashStamps = new int[capacity];
            _prevHashGeneration = 1;
            return;
        }

        int nextGen = _prevHashGeneration + 1;
        if (nextGen == 0)
        {
            Array.Clear(_prevHashStamps);
            nextGen = 1;
        }

        _prevHashGeneration = nextGen;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void InsertPreviousHash(ulong key, int value)
    {
        int mask = _prevHashKeys.Length - 1;
        int slot = HashPairKey(key) & mask;
        int gen = _prevHashGeneration;
        while (_prevHashStamps[slot] == gen)
        {
            slot = (slot + 1) & mask;
        }

        _prevHashStamps[slot] = gen;
        _prevHashKeys[slot] = key;
        _prevHashValues[slot] = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FindPreviousHash(ulong key)
    {
        int mask = _prevHashKeys.Length - 1;
        int idx = HashPairKey(key) & mask;
        int gen = _prevHashGeneration;
        while (_prevHashStamps[idx] == gen)
        {
            if (_prevHashKeys[idx] == key)
            {
                return _prevHashValues[idx];
            }

            idx = (idx + 1) & mask;
        }

        return -1;
    }

    /// <summary>
    /// Carries previous impulses into matching points by feature id, unless the
    /// matched point's witnesses moved further in one step than
    /// <see cref="PhysicsConstants.ContactPersistentThresholdSq"/> allows: a
    /// feature that jumped is a different piece of geometry, and spending an
    /// impulse earned elsewhere on it is how a solver invents motion.
    /// </summary>
    private static void WarmStart(ref Contact3D current, in Contact3D previous)
    {
        Manifold3D manifold = current.Manifold;
        Manifold3D old = previous.Manifold;
        for (int p = 0; p < manifold.Count; p++)
        {
            ContactPoint3D point = manifold[p];
            for (int q = 0; q < old.Count; q++)
            {
                ContactPoint3D carried = old[q];
                if (carried.Id != point.Id)
                {
                    continue;
                }

                if (SameWitnessPlace(carried, point))
                {
                    ContactPoint3D updated = point;
                    updated.NormalImpulse = carried.NormalImpulse;
                    updated.TangentImpulse1 = carried.TangentImpulse1;
                    updated.TangentImpulse2 = carried.TangentImpulse2;
                    manifold.SetPoint(p, updated);
                }

                break;
            }
        }

        current.Manifold = manifold;
    }

    /// <summary>Whether both witnesses of a carried point stayed inside the persistence threshold.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SameWitnessPlace(in ContactPoint3D carried, in ContactPoint3D point)
    {
        Vec3 driftA = point.PositionA - carried.PositionA;
        Vec3 driftB = point.PositionB - carried.PositionB;
        return driftA.LengthSquared() <= PhysicsConstants.ContactPersistentThresholdSq &&
            driftB.LengthSquared() <= PhysicsConstants.ContactPersistentThresholdSq;
    }

    /// <summary>Builds a contact from a broadphase pair; filters and narrowphase run here.</summary>
    private bool TryBuildContact(ShapeId shapeA, ShapeId shapeB, out Contact3D contact)
    {
        contact = default;
        if (!_shapes.IsValid(shapeA) || !_shapes.IsValid(shapeB))
        {
            return false;
        }

        ref ShapeRecord recordA = ref _shapes.Record(shapeA);
        ref ShapeRecord recordB = ref _shapes.Record(shapeB);
        if (recordA.Body == recordB.Body)
        {
            return false;
        }

        ref BodyState stateA = ref _bodies.Slot(recordA.Body);
        ref BodyState stateB = ref _bodies.Slot(recordB.Body);
        if (stateA.Type == BodyType.Static && stateB.Type == BodyType.Static)
        {
            return false;
        }

        if ((stateA.Flags & BodyFlags.Active) == 0 || (stateB.Flags & BodyFlags.Active) == 0)
        {
            return false;
        }

        if (!CollisionFilter.ShouldCollide(in recordA.Filter, in recordB.Filter))
        {
            return false;
        }

        // Curved prisms, hulls, meshes, heightfields and everything touching
        // them resolve through EPA over oriented supports; analytic rows above
        // already handled the rest.
        if (recordA.Kind is ColliderKind.Cylinder or ColliderKind.Cone
            or ColliderKind.Hull or ColliderKind.Mesh or ColliderKind.Heightfield
            || recordB.Kind is ColliderKind.Cylinder or ColliderKind.Cone
            or ColliderKind.Hull or ColliderKind.Mesh or ColliderKind.Heightfield)
        {
            AnyCollider colliderA = AnyCollider.FromRecord(in recordA, _shapes.GetWorldFrame(shapeA));
            AnyCollider colliderB = AnyCollider.FromRecord(in recordB, _shapes.GetWorldFrame(shapeB));
            if (!Epa3D.ComputePenetration(colliderA, colliderB, out Manifold3D epa))
            {
                return false;
            }

            contact = new Contact3D
            {
                BodyA = recordA.Body,
                BodyB = recordB.Body,
                ShapeA = shapeA,
                ShapeB = shapeB,
                IsSensor = recordA.IsSensor || recordB.IsSensor,
                Manifold = epa,
            };
            return true;
        }

        if (!EvaluateNarrowphase(shapeA, in recordA, shapeB, in recordB, out Manifold3D rest))
        {
            return false;
        }

        contact = new Contact3D
        {
            BodyA = recordA.Body,
            BodyB = recordB.Body,
            ShapeA = shapeA,
            ShapeB = shapeB,
            IsSensor = recordA.IsSensor || recordB.IsSensor,
            Manifold = rest,
        };
        return true;
    }

    /// <summary>Dispatches the pair to the typed narrowphase by collider kinds.</summary>
    private bool EvaluateNarrowphase(
        ShapeId shapeA, in ShapeRecord recordA,
        ShapeId shapeB, in ShapeRecord recordB,
        out Manifold3D manifold)
    {
        if (recordA.Kind == ColliderKind.Sphere && recordB.Kind == ColliderKind.Sphere)
        {
            Sphere3 worldA = _shapes.GetWorldSphere(shapeA);
            Sphere3 worldB = _shapes.GetWorldSphere(shapeB);
            return Penetration3D.SphereSphere(in worldA, in worldB, out manifold);
        }

        if (recordA.Kind == ColliderKind.Capsule && recordB.Kind == ColliderKind.Capsule)
        {
            Capsule3 worldA = _shapes.GetWorldCapsule(shapeA);
            Capsule3 worldB = _shapes.GetWorldCapsule(shapeB);
            return Penetration3D.CapsuleCapsule(in worldA, in worldB, out manifold);
        }

        if (recordA.Kind == ColliderKind.Capsule && recordB.Kind == ColliderKind.Sphere)
        {
            Capsule3 worldCapsule = _shapes.GetWorldCapsule(shapeA);
            Sphere3 worldSphere = _shapes.GetWorldSphere(shapeB);
            return Penetration3D.CapsuleSphere(in worldCapsule, in worldSphere, out manifold);
        }

        if (recordA.Kind == ColliderKind.Sphere && recordB.Kind == ColliderKind.Capsule)
        {
            Capsule3 worldCapsule = _shapes.GetWorldCapsule(shapeB);
            Sphere3 worldSphere = _shapes.GetWorldSphere(shapeA);
            bool hit = Penetration3D.CapsuleSphere(in worldCapsule, in worldSphere, out manifold);
            if (hit)
            {
                FlipManifold(ref manifold);
            }

            return hit;
        }

        if (recordA.Kind == ColliderKind.Capsule && recordB.Kind == ColliderKind.Box)
        {
            Capsule3 worldCapsule = _shapes.GetWorldCapsule(shapeA);
            Box3 localBox = recordB.LocalBox;
            RigidTransform3D boxFrame = _shapes.GetWorldFrame(shapeB);
            return Penetration3D.CapsuleBox(in worldCapsule, in localBox, boxFrame, out manifold);
        }

        if (recordA.Kind == ColliderKind.Box && recordB.Kind == ColliderKind.Capsule)
        {
            Capsule3 worldCapsule = _shapes.GetWorldCapsule(shapeB);
            Box3 localBox = recordA.LocalBox;
            RigidTransform3D boxFrame = _shapes.GetWorldFrame(shapeA);
            bool hit = Penetration3D.CapsuleBox(in worldCapsule, in localBox, boxFrame, out manifold);
            if (hit)
            {
                FlipManifold(ref manifold);
            }

            return hit;
        }

        if (recordA.Kind == ColliderKind.Sphere)
        {
            Sphere3 worldSphere = _shapes.GetWorldSphere(shapeA);
            Box3 localBox = recordB.LocalBox;
            RigidTransform3D boxFrame = _shapes.GetWorldFrame(shapeB);
            return Penetration3D.SphereBox(in worldSphere, in localBox, boxFrame, out manifold);
        }

        if (recordB.Kind == ColliderKind.Sphere)
        {
            Sphere3 worldSphere = _shapes.GetWorldSphere(shapeB);
            Box3 localBox = recordA.LocalBox;
            RigidTransform3D boxFrame = _shapes.GetWorldFrame(shapeA);
            bool hit = Penetration3D.SphereBox(in worldSphere, in localBox, boxFrame, out manifold);
            if (hit)
            {
                FlipManifold(ref manifold);
            }

            return hit;
        }

        Box3 localA = recordA.LocalBox;
        RigidTransform3D frameA = _shapes.GetWorldFrame(shapeA);
        Box3 localB = recordB.LocalBox;
        RigidTransform3D frameB = _shapes.GetWorldFrame(shapeB);
        return Penetration3D.BoxBox(in localA, frameA, in localB, frameB, out manifold);
    }

    /// <summary>Swaps a manifold so the normal points from B toward A after a flipped dispatch.</summary>
    private static void FlipManifold(ref Manifold3D manifold)
    {
        manifold.Normal = manifold.Normal * -1.0f;
        for (int p = 0; p < manifold.Count; p++)
        {
            ContactPoint3D point = manifold[p];
            (point.PositionA, point.PositionB) = (point.PositionB, point.PositionA);
            manifold.SetPoint(p, point);
        }
    }

    private struct BounceOverlapCollector : ISpatialVisitor<ShapeId, BounceQueryContext>
    {
        public bool OnOverlap(SpatialItemId itemId, ShapeId otherShape, in Aabb3D box, ref BounceQueryContext ctx)
        {
            if (otherShape == ctx.SelfShape)
            {
                return true;
            }

            ShapeId first = ctx.SelfShape.RawValue <= otherShape.RawValue ? ctx.SelfShape : otherShape;
            ShapeId second = ctx.SelfShape.RawValue <= otherShape.RawValue ? otherShape : ctx.SelfShape;
            BroadPair[] pairs = ctx.World._currentPairs;
            int count = ctx.World._currentPairCount;
            for (int i = 0; i < count; i++)
            {
                if (pairs[i].First == first && pairs[i].Second == second)
                {
                    return true;
                }
            }

            if (count >= pairs.Length)
            {
                Array.Resize(ref ctx.World._currentPairs, pairs.Length * 2);
                pairs = ctx.World._currentPairs;
            }

            pairs[ctx.World._currentPairCount++] = new BroadPair(first, second);
            return true;
        }
    }

    private struct BounceQueryContext
    {
        public World World;
        public ShapeId SelfShape;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RequeryBouncedBodies(float remainingDt)
    {
        float halfDtSq = 0.5f * remainingDt * remainingDt;
        var collector = new BounceOverlapCollector();
        var ctx = new BounceQueryContext { World = this };

        for (int i = 0; i < _previousCount; i++)
        {
            RequeryBouncedBody(_previous[i].BodyA, remainingDt, halfDtSq, ref collector, ref ctx);
            RequeryBouncedBody(_previous[i].BodyB, remainingDt, halfDtSq, ref collector, ref ctx);
        }
    }

    private void RequeryBouncedBody(
        BodyId bodyId, float remainingDt, float halfDtSq,
        ref BounceOverlapCollector collector, ref BounceQueryContext ctx)
    {
        if (!_bodies.IsValid(bodyId))
        {
            return;
        }

        ref BodyState body = ref _bodies.Slot(bodyId);
        if (body.Type == BodyType.Static || (body.Flags & (BodyFlags.Awake | BodyFlags.Active)) != (BodyFlags.Awake | BodyFlags.Active))
        {
            return;
        }

        Vec3 travel = (body.LinearVelocity * remainingDt) + (Gravity * halfDtSq);
        _shapes.SyncBodySwept(_bodies, _tree, body.FirstShape, in travel);

        int current = body.FirstShape;
        while (current != -1)
        {
            ShapeId shapeId = ShapeId.FromIndex(current);
            ref ShapeRecord shape = ref _shapes.Record(shapeId);
            Aabb3D endBox = new(shape.WorldAabb.Min + travel, shape.WorldAabb.Max + travel);
            Aabb3D swept = Aabb3D.CreateMerged(in shape.WorldAabb, in endBox);
            ctx.SelfShape = shapeId;
            _tree.QueryOverlaps(in swept, ref collector, ref ctx);
            current = shape.NextShape;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SyncSweptAwakeBodies(float fullDt)
    {
        float halfDtSq = 0.5f * fullDt * fullDt;
        for (int slot = 0; slot < _bodies.SlotCapacity; slot++)
        {
            if (!_bodies.IsSlotLive(slot))
            {
                continue;
            }

            ref BodyState body = ref _bodies.SlotByIndex(slot);
            if (body.Type == BodyType.Static || (body.Flags & (BodyFlags.Awake | BodyFlags.Active)) != (BodyFlags.Awake | BodyFlags.Active))
            {
                continue;
            }

            Vec3 travel = (body.LinearVelocity * fullDt) + (Gravity * halfDtSq);
            _shapes.SyncBodySwept(_bodies, _tree, body.FirstShape, in travel);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SyncAwakeBodies()
    {
        for (int slot = 0; slot < _bodies.SlotCapacity; slot++)
        {
            if (!_bodies.IsSlotLive(slot))
            {
                continue;
            }

            ref BodyState body = ref _bodies.SlotByIndex(slot);
            if (body.Type == BodyType.Static || (body.Flags & (BodyFlags.Awake | BodyFlags.Active)) != (BodyFlags.Awake | BodyFlags.Active))
            {
                continue;
            }

            _shapes.SyncBodyShapes(_bodies, _tree, body.FirstShape);
        }
    }

    /// <summary>
    /// Wakes both sides of a pair that just appeared and queues them as seeds, so
    /// the propagation that follows carries the wake on to whatever rests on the
    /// bodies the collision struck.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WakePair(BodyId bodyA, BodyId bodyB)
    {
        EnqueueWakeSlot(BodyStore.SlotOf(bodyA));
        EnqueueWakeSlot(BodyStore.SlotOf(bodyB));
    }

    /// <summary>
    /// Opens the step's wake propagation. Immovable bodies placed outside the
    /// integrator are put into the broadphase and wake the dynamic bodies
    /// overlapping the volume their placement swept; dynamic bodies a caller set
    /// into motion seed the walk directly. <see cref="SyncAwakeBodies"/> skips
    /// immovable bodies and <see cref="WakePair"/> only fires on a pair that
    /// appeared, so without this pass a support withdrawn from under a resting
    /// body leaves it asleep on nothing, and a body shoved into a sleeping stack
    /// drags no one with it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DrainWakeTriggers()
    {
        int relocations = _bodies.RelocationCount;
        int seeds = _bodies.WakeSeedCount;
        if (relocations == 0 && seeds == 0)
        {
            return;
        }

        BeginWakePropagation();
        ReadOnlySpan<int> relocated = _bodies.RelocatedSlots;
        for (int i = 0; i < relocated.Length; i++)
        {
            int slot = relocated[i];
            if (_bodies.IsSlotLive(slot) && _bodies.SlotType(slot) != BodyType.Dynamic)
            {
                RelocateBody(BodyId.FromIndex(slot));
            }
        }

        ReadOnlySpan<int> motionSeeds = _bodies.WakeSeedSlots;
        for (int i = 0; i < motionSeeds.Length; i++)
        {
            EnqueueWakeSlot(motionSeeds[i]);
        }

        PropagateWakes();
        _bodies.ClearRelocations();
        _bodies.ClearWakeSeeds();
    }

    /// <summary>Re-inserts one relocated body's shapes and wakes what the move swept through.</summary>
    private void RelocateBody(BodyId bodyId)
    {
        ref BodyState body = ref _bodies.Slot(bodyId);
        if (body.FirstShape == -1)
        {
            return;
        }

        // Cached bounds hold the pre-placement box until SyncBody refreshes them, so the two passes bracket the move.
        Aabb3D swept = Aabb3D.Empty;
        int current = body.FirstShape;
        while (current != -1)
        {
            ref ShapeRecord record = ref _shapes.Record(ShapeId.FromIndex(current));
            swept = Aabb3D.CreateMerged(in swept, in record.WorldAabb);
            current = record.NextShape;
        }

        _shapes.SyncBody(_bodies, _tree, bodyId);

        current = body.FirstShape;
        while (current != -1)
        {
            ref ShapeRecord record = ref _shapes.Record(ShapeId.FromIndex(current));
            swept = Aabb3D.CreateMerged(in swept, in record.WorldAabb);
            current = record.NextShape;
        }

        Aabb3D volume = swept.Expanded(RelocationWakeMargin);
        WakeTargets targets = new(this, bodyId);
        RelocationWakeCollector collector = default;
        _tree.QueryOverlaps(in volume, ref collector, ref targets);
    }

    /// <summary>Wake targets of a relocation sweep: the dynamic owners of the visited shapes.</summary>
    private ref struct WakeTargets
    {
        private readonly World _world;
        private readonly BodyId _moved;

        public WakeTargets(World world, BodyId moved)
        {
            _world = world;
            _moved = moved;
        }

        public readonly void Wake(ShapeId shapeId)
        {
            if (!_world._shapes.IsValid(shapeId))
            {
                return;
            }

            BodyId owner = _world._shapes.Record(shapeId).Body;
            if (owner == _moved)
            {
                return;
            }

            _world.EnqueueWakeSlot(BodyStore.SlotOf(owner));
        }
    }

    /// <summary>Reports every shape overlapping the swept volume of a relocated support.</summary>
    private struct RelocationWakeCollector : ISpatialVisitor<ShapeId, WakeTargets>
    {
        public readonly bool OnOverlap(SpatialItemId itemId, ShapeId userData, in Aabb3D box, ref WakeTargets context)
        {
            context.Wake(userData);
            return true;
        }
    }

    /// <summary>
    /// Opens one bounded wake propagation: a body is marked and queued at most
    /// once per pass, so nothing rescans the contact graph per wake.
    /// </summary>
    internal void BeginWakePropagation()
    {
        EnsureWakeCapacity(_bodies.SlotCapacity);
        _wakeTop = 0;
        _wakePeakTop = 0;
        _wakePushes = 0;
        _wakeVisits = 0;
        if (_wakeGeneration == int.MaxValue)
        {
            Array.Clear(_wakeMarks, 0, _wakeMarks.Length);
            _wakeGeneration = 0;
        }

        _wakeGeneration++;
    }

    /// <summary>Slots the open wake pass has queued and not yet walked.</summary>
    internal int WakeQueueLength => _wakeTop;

    /// <summary>Most slots the open wake pass ever held queued at once.</summary>
    internal int WakeQueuePeakLength => _wakePeakTop;

    /// <summary>Slots the open wake pass has queued, counting the seed.</summary>
    internal int WakePushCount => _wakePushes;

    /// <summary>Slots the open wake pass has popped off the worklist.</summary>
    internal int WakeVisitCount => _wakeVisits;

    /// <summary>
    /// Queues a wake target and marks it awake; this is the only place the walk
    /// writes the awake bit. Already-awake bodies enter the queue too, because
    /// the sleeping bodies resting on them are reached only through them, and a
    /// body the integrator will not simulate never enters it: scenery and
    /// kinematics keep the sleep bits the caller gave them.
    /// </summary>
    internal void EnqueueWakeSlot(int slot)
    {
        if (!_bodies.IsSlotLive(slot) || _bodies.SlotType(slot) != BodyType.Dynamic || _wakeMarks[slot] == _wakeGeneration)
        {
            return;
        }

        _wakeMarks[slot] = _wakeGeneration;
        _wakeWorklist[_wakeTop++] = slot;
        _wakePushes++;
        _wakePeakTop = Math.Max(_wakePeakTop, _wakeTop);
        BodyId bodyId = BodyId.FromIndex(slot);
        if ((_bodies.Slot(bodyId).Flags & BodyFlags.Awake) == 0)
        {
            _bodies.SetAwake(bodyId, true);
        }
    }

    /// <summary>
    /// Drains the worklist across the contact graph, visiting every body once and
    /// never more bodies than there are slots: the bound is enforced here, so a
    /// pass that rescanned a body would stop with a count to report instead of
    /// spinning on a reconvergent graph.
    /// </summary>
    internal void PropagateWakes()
    {
        if (_wakeTop == 0)
        {
            return;
        }

        BuildContactAdjacency();
        int visitBound = _wakeMarks.Length;
        while (_wakeTop > 0 && _wakeVisits < visitBound)
        {
            int slot = _wakeWorklist[--_wakeTop];
            _wakeVisits++;
            int rowEnd = _wakeRowStart[slot + 1];
            for (int edge = _wakeRowStart[slot]; edge < rowEnd; edge++)
            {
                EnqueueWakeSlot(_wakeAdjacency[edge]);
            }
        }
    }

    /// <summary>
    /// Packs the live contact pairs into per-body rows once per propagation.
    /// Only dynamic-dynamic edges are walkable: a shared support couples nothing,
    /// the same rule that keeps the island pass from unioning through scenery, so
    /// a withdrawn wall can never drag every body on the ground awake with it.
    /// </summary>
    internal void BuildContactAdjacency()
    {
        int capacity = _bodies.SlotCapacity;
        EnsureWakeCapacity(capacity);
        Array.Clear(_wakeFill, 0, capacity);

        int edgeCount = 0;
        for (int i = 0; i < _contactCount; i++)
        {
            int slotA = BodyStore.SlotOf(_contacts[i].BodyA);
            int slotB = BodyStore.SlotOf(_contacts[i].BodyB);
            if (!IsWakeWalkablePair(slotA, slotB))
            {
                continue;
            }

            _wakeFill[slotA]++;
            _wakeFill[slotB]++;
            edgeCount += 2;
        }

        if (_wakeAdjacency.Length < edgeCount)
        {
            Array.Resize(ref _wakeAdjacency, Math.Max(edgeCount, InitialContactCapacity));
        }

        int running = 0;
        for (int slot = 0; slot < capacity; slot++)
        {
            _wakeRowStart[slot] = running;
            running += _wakeFill[slot];
            _wakeFill[slot] = _wakeRowStart[slot];
        }

        _wakeRowStart[capacity] = running;

        for (int i = 0; i < _contactCount; i++)
        {
            int slotA = BodyStore.SlotOf(_contacts[i].BodyA);
            int slotB = BodyStore.SlotOf(_contacts[i].BodyB);
            if (!IsWakeWalkablePair(slotA, slotB))
            {
                continue;
            }

            _wakeAdjacency[_wakeFill[slotA]++] = slotB;
            _wakeAdjacency[_wakeFill[slotB]++] = slotA;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsWakeWalkablePair(int slotA, int slotB) =>
        _bodies.IsSlotLive(slotA) && _bodies.IsSlotLive(slotB) &&
        _bodies.SlotType(slotA) == BodyType.Dynamic && _bodies.SlotType(slotB) == BodyType.Dynamic;

    /// <summary>Adjacency entries of the last build that lead to a body of <paramref name="target"/>.</summary>
    internal int CountWakeAdjacencyEntries(BodyType target)
    {
        int capacity = _bodies.SlotCapacity;
        int entries = 0;
        for (int slot = 0; slot < capacity; slot++)
        {
            int rowEnd = _wakeRowStart[slot + 1];
            for (int edge = _wakeRowStart[slot]; edge < rowEnd; edge++)
            {
                int neighbour = _wakeAdjacency[edge];
                if (_bodies.IsSlotLive(neighbour) && _bodies.SlotType(neighbour) == target)
                {
                    entries++;
                }
            }
        }

        return entries;
    }

    private void EnsureWakeCapacity(int capacity)
    {
        if (capacity <= _wakeSlotCapacity)
        {
            return;
        }

        Array.Resize(ref _wakeWorklist, capacity);
        Array.Resize(ref _wakeMarks, capacity);
        Array.Resize(ref _wakeFill, capacity);
        Array.Resize(ref _wakeRowStart, capacity + 1);
        _wakeSlotCapacity = capacity;
    }

    /// <summary>
    /// Counts the slices so no awake body the world is watching outruns
    /// <see cref="CcdSweepStep"/> in one slice.
    /// <see cref="SolverFlags.ContinuousDetection"/> puts the sweep-marked
    /// bodies under that rule and <see cref="SolverFlags.SubStepping"/> extends
    /// it to every fast awake dynamic body; with neither set the step never
    /// subdivides.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private int CcdSliceCount(float dt)
    {
        bool sweepBullets = (Flags & SolverFlags.ContinuousDetection) != 0;
        bool sliceFastBodies = (Flags & SolverFlags.SubStepping) != 0;
        if (!sweepBullets && !sliceFastBodies)
        {
            return 1;
        }

        float furthest = 0.0f;

        for (int slot = 0; slot < _bodies.SlotCapacity; slot++)
        {
            if (!_bodies.IsSlotLive(slot))
            {
                continue;
            }

            BodyId bodyId = BodyId.FromIndex(slot);
            ref readonly BodyState body = ref _bodies.Slot(bodyId);
            if (body.Type != BodyType.Dynamic || (body.Flags & BodyFlags.Awake) == 0)
            {
                continue;
            }

            bool watched = (body.Flags & BodyFlags.Bullet) != 0 ? sweepBullets : sliceFastBodies;
            if (!watched)
            {
                continue;
            }

            float travel = body.LinearVelocity.Length() * dt;
            if (travel > furthest)
            {
                furthest = travel;
            }

            float spin = body.AngularVelocity.Length() * BulletRadius(in body) * dt;
            if (spin > furthest)
            {
                furthest = spin;
            }
        }

        if (furthest <= CcdSweepStep)
        {
            return 1;
        }

        int slices = (int)MathF.Ceiling(furthest / CcdSweepStep);
        return Math.Clamp(slices, 1, MaxCcdSubsteps);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float BulletRadius(in BodyState body)
    {
        float radius = 0.0f;
        int current = body.FirstShape;
        while (current != -1)
        {
            ShapeId shapeId = ShapeId.FromIndex(current);
            if (!_shapes.IsValid(shapeId))
            {
                break;
            }

            Aabb3D box = _shapes.GetWorldAabb(shapeId);
            Vec3 extents = box.Extents;
            float halfDiagonal = extents.Length();
            float off = (box.Center - body.Position).Length();
            float far = halfDiagonal + off;
            if (far > radius)
            {
                radius = far;
            }

            current = _shapes.Record(shapeId).NextShape;
        }

        return radius;
    }

    /// <summary>Snapshots the step-open contact pairs for event diffing.</summary>
    private void SnapshotStepPairs()
    {
        if (_stepPairs.Length < _contactCount)
        {
            Array.Resize(ref _stepPairs, _contactCount * 2);
        }

        for (int i = 0; i < _contactCount; i++)
        {
            _stepPairs[i] = new BroadPair(_contacts[i].ShapeA, _contacts[i].ShapeB);
        }

        _stepPairCount = _contactCount;
    }

    /// <summary>Runs the island sleep pass over the contact and joint graph.</summary>
    private void UpdateIslands(float dt)
    {
        if ((Flags & SolverFlags.SleepingBodies) == 0)
        {
            return;
        }

        var parameters = new SimulationParameters3D(dt, TimeToSleep, LinearSleepTolerance, AngularSleepTolerance);

        ContactPair3D[] rentedContacts = _contactCount > 0
            ? ArrayPool<ContactPair3D>.Shared.Rent(_contactCount)
            : [];
        for (int i = 0; i < _contactCount; i++)
        {
            rentedContacts[i] = new ContactPair3D(_contacts[i].BodyA, _contacts[i].BodyB);
        }

        int jointBudget = _joints.Count;
        JointPair3D[] rentedJoints = jointBudget > 0
            ? ArrayPool<JointPair3D>.Shared.Rent(jointBudget)
            : [];
        int jointPairs = _joints.CopyJointPairs(rentedJoints.AsSpan(0, jointBudget));

        try
        {
            _islands.UpdateSleep(
                _bodies,
                rentedContacts.AsSpan(0, _contactCount),
                rentedJoints.AsSpan(0, jointPairs),
                in parameters);
        }
        finally
        {
            if (rentedContacts.Length > 0)
            {
                ArrayPool<ContactPair3D>.Shared.Return(rentedContacts);
            }

            if (rentedJoints.Length > 0)
            {
                ArrayPool<JointPair3D>.Shared.Return(rentedJoints);
            }
        }
    }

    /// <summary>Runs one slice with the caller's callback surface: pre-solve on the first slice, post-solve on the last.</summary>
    private void StepSliceCallback<THandler, TContext>(
        float h, float fullDt, int slice, int slices, bool sweptCcd, bool emitPreSolve, bool emitPostSolve, THandler handler, ref TContext context)
        where THandler : IContactSolverCallbacks<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        int velocitySweeps = SweepBudget(VelocityIterations, slice, slices);
        int positionSweeps = SweepBudget(PositionIterations, slice, slices);
        bool solveVelocities = (Flags & SolverFlags.VelocityConstraints) != 0;
        bool pushPositions = (Flags & SolverFlags.PositionCorrection) != 0;

        DrainWakeTriggers();
        if (WorkerThreads > 1 && _bodies.Count >= 256)
        {
            _bodies.IntegrateVelocitiesParallel(h, Gravity, AutoClearForces, WorkerThreads);
        }
        else
        {
            _bodies.IntegrateVelocities(h, Gravity, AutoClearForces);
        }
        bool syncBroadphase = !sweptCcd && slice == 0 && (!_broadphaseSynced || _bodies.HasExternalDynamicMove);
        CollectSliceContacts(syncBroadphase, sweptCcd, slice, fullDt);

        Span<Contact3D> span = _contacts.AsSpan(0, _contactCount);
        if (solveVelocities)
        {
            if (emitPreSolve)
            {
                PreSolveContext<THandler, TContext> pre = new(_shapes);
                ContactSolver.InitVelocityConstraints(_bodies, _shapes, span, ref pre, ref context);
                RecordCarriedTunings();
            }
            else
            {
                FrozenTuningContext<TContext> frozen = new(this);
                ContactSolver.InitVelocityConstraints(_bodies, _shapes, span, ref frozen, ref context);
            }

            LastVelocitySweeps += velocitySweeps;
            ContactSolver.SolveVelocityPass(_bodies, _shapes, span, velocitySweeps, _jobs, _contactJobState);
        }

        if (_joints.Count > 0)
        {
            JointSolver.SolveSpringPass(_bodies, _joints, h);
            JointSolver.SolveVelocity(_bodies, _joints, h, velocitySweeps, _jobs, _jointJobState);
        }

        if (emitPostSolve)
        {
            PostSolveContext<THandler, TContext> post = new();
            ContactSolver.ReportPostSolve(span, ref post, ref context);
        }

        IntegrateSlicePositions(h, slices);

        if (pushPositions)
        {
            LastPositionSweeps += positionSweeps;
            ContactSolver.SolvePositions(_bodies, span, positionSweeps);
        }

        if (_joints.Count > 0)
        {
            JointSolver.SolvePositionPass(_bodies, _joints);
        }

        if (!sweptCcd || slice == slices - 1)
        {
            SyncAwakeBodies();
            _broadphaseSynced = true;
        }
    }

    /// <summary>Records the tuning the pre-solve callback left behind, per shape pair, for the slices that follow it.</summary>
    private void RecordCarriedTunings()
    {
        _carriedTuningCount = 0;
        for (int i = 0; i < _contactCount; i++)
        {
            if (_carriedTuningCount >= _carriedTunings.Length)
            {
                Array.Resize(ref _carriedTunings, _carriedTunings.Length * 2);
            }

            _carriedTunings[_carriedTuningCount++] = new CarriedTuning(
                _contacts[i].ShapeA, _contacts[i].ShapeB, _contacts[i].Tuning);
        }
    }

    /// <summary>Index of the recorded tuning of a shape pair, or -1.</summary>
    private int FindCarriedTuning(ShapeId shapeA, ShapeId shapeB)
    {
        for (int i = 0; i < _carriedTuningCount; i++)
        {
            if (_carriedTunings[i].ShapeA == shapeA && _carriedTunings[i].ShapeB == shapeB)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Sink for the slices that follow the pre-solve one: it re-seeds each pair
    /// with the tuning the callback left behind and never calls the handler
    /// again, so a rewrite made once per step holds for every slice of the step.
    /// </summary>
    private readonly struct FrozenTuningContext<TContext>(World world)
        : IContactSolveContext<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        private readonly World _world = world;

        public readonly ContactTuning Tune(ref readonly Contact3D contact, ref TContext context)
        {
            int carried = _world.FindCarriedTuning(contact.ShapeA, contact.ShapeB);
            if (carried >= 0)
            {
                return _world._carriedTunings[carried].Tuning;
            }

            ref readonly ShapeRecord recordA = ref _world._shapes.Record(contact.ShapeA);
            ref readonly ShapeRecord recordB = ref _world._shapes.Record(contact.ShapeB);
            return ContactSolver.DefaultTuning(in recordA.Material, in recordB.Material);
        }

        public readonly void PreSolve(ref Contact3D contact, ref Manifold3D manifold, ref ContactTuning tuning, ref TContext context)
        {
        }

        public readonly void PostSolve(ref readonly Contact3D contact, in Manifold3D manifold, in ContactImpulses impulses, ref TContext context)
        {
        }
    }

    /// <summary>Unit caller state for sink contexts that need none.</summary>
    private ref struct NoSolveState;

    /// <summary>Pre-solve sink: combines pair tuning from the materials and fires the handler.</summary>
    private readonly struct PreSolveContext<THandler, TContext>(ShapeStore shapes)
        : IContactSolveContext<Contact3D, Manifold3D, TContext>
        where THandler : IContactSolverCallbacks<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        private readonly ShapeStore _shapes = shapes;

        public readonly ContactTuning Tune(ref readonly Contact3D contact, ref TContext context)
        {
            ref readonly ShapeRecord recordA = ref _shapes.Record(contact.ShapeA);
            ref readonly ShapeRecord recordB = ref _shapes.Record(contact.ShapeB);
            return ContactSolver.DefaultTuning(in recordA.Material, in recordB.Material);
        }

        public readonly void PreSolve(ref Contact3D contact, ref Manifold3D manifold, ref ContactTuning tuning, ref TContext context) =>
            THandler.OnPreSolve(ref contact, ref manifold, ref tuning, ref context);

        public readonly void PostSolve(ref readonly Contact3D contact, in Manifold3D manifold, in ContactImpulses impulses, ref TContext context)
        {
        }
    }

    /// <summary>Post-solve sink: forwards accumulated impulses to the handler.</summary>
    private readonly struct PostSolveContext<THandler, TContext>
        : IContactSolveContext<Contact3D, Manifold3D, TContext>
        where THandler : IContactSolverCallbacks<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        public readonly ContactTuning Tune(ref readonly Contact3D contact, ref TContext context) => default;

        public readonly void PreSolve(ref Contact3D contact, ref Manifold3D manifold, ref ContactTuning tuning, ref TContext context)
        {
        }

        public readonly void PostSolve(ref readonly Contact3D contact, in Manifold3D manifold, in ContactImpulses impulses, ref TContext context) =>
            THandler.OnPostSolve(in contact, in manifold, in impulses, ref context);
    }

    /// <summary>Post-solve sink: records accumulated impulses as world notices.</summary>
    private readonly struct ImpulseNoticeContext(World world)
        : IContactSolveContext<Contact3D, Manifold3D, NoSolveState>
    {
        private readonly World _world = world;

        public ContactTuning Tune(ref readonly Contact3D contact, ref NoSolveState context) => default;

        public void PreSolve(ref Contact3D contact, ref Manifold3D manifold, ref ContactTuning tuning, ref NoSolveState context)
        {
        }

        public void PostSolve(ref readonly Contact3D contact, in Manifold3D manifold, in ContactImpulses impulses, ref NoSolveState context)
        {
            if (manifold.Count == 0)
            {
                return;
            }

            _world.AddImpulseEvent(
                contact.ShapeA, contact.ShapeB, contact.BodyA, contact.BodyB,
                impulses.Count, impulses.NormalAt(0), impulses.TangentAt(0),
                manifold.Count > 1 ? impulses.NormalAt(1) : 0.0f,
                manifold.Count > 1 ? impulses.TangentAt(1) : 0.0f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddImpulseEvent(
        ShapeId shapeA, ShapeId shapeB, BodyId bodyA, BodyId bodyB,
        int pointCount, float normal0, float tangent0, float normal1, float tangent1)
    {
        if (_impulseEventCount >= _impulseEvents.Length)
        {
            Array.Resize(ref _impulseEvents, Math.Max(_impulseEvents.Length * 2, 1));
        }

        _impulseEvents[_impulseEventCount++] = new ContactImpulseEvent(
            shapeA, shapeB, bodyA, bodyB, pointCount, normal0, tangent0, normal1, tangent1);
    }
    /// <summary>Diffs the confirmed contact sets into begin/stay/end events.</summary>
    private void PublishContactEvents()
    {
        bool hasStepPairs = _stepPairCount > 0;
        if (hasStepPairs)
        {
            if (_stepPairAlive.Length < _stepPairCount)
            {
                _stepPairAlive = new bool[Math.Max(_stepPairCount, InitialContactCapacity)];
            }
            else
            {
                Array.Clear(_stepPairAlive, 0, _stepPairCount);
            }

            PreparePreviousHashTable(_stepPairCount);
            for (int j = 0; j < _stepPairCount; j++)
            {
                InsertPreviousHash(PackPairKey(_stepPairs[j].First, _stepPairs[j].Second), j);
            }
        }

        for (int i = 0; i < _contactCount; i++)
        {
            int match = hasStepPairs ? FindPreviousHash(PackPairKey(_contacts[i].ShapeA, _contacts[i].ShapeB)) : -1;
            if (match < 0)
            {
                PushEvent(_contacts[i].ShapeA, _contacts[i].ShapeB, ContactEventType.Began);
            }
            else
            {
                _stepPairAlive[match] = true;
                PushEvent(_contacts[i].ShapeA, _contacts[i].ShapeB, ContactEventType.Stay);
            }
        }

        for (int j = 0; j < _stepPairCount; j++)
        {
            if (!_stepPairAlive[j])
            {
                PushEvent(_stepPairs[j].First, _stepPairs[j].Second, ContactEventType.Ended);
            }
        }
    }

    /// <summary>Appends a pair event, growing the buffer on demand.</summary>
    private void PushEvent(ShapeId shapeA, ShapeId shapeB, ContactEventType type)
    {
        if (!_shapes.IsValid(shapeA) || !_shapes.IsValid(shapeB))
        {
            return;
        }

        if (_eventCount >= _events.Length)
        {
            Array.Resize(ref _events, _events.Length * 2);
        }

        BodyId bodyA = _shapes.GetBody(shapeA);
        BodyId bodyB = _shapes.GetBody(shapeB);
        _events[_eventCount++] = new ContactEvent(shapeA, shapeB, bodyA, bodyB, type);

        if (_shapes.IsSensor(shapeA) || _shapes.IsSensor(shapeB))
        {
            if (_sensorEventCount >= _sensorEvents.Length)
            {
                Array.Resize(ref _sensorEvents, _sensorEvents.Length * 2);
            }

            _sensorEvents[_sensorEventCount++] = new SensorEvent(
                shapeA, shapeB, bodyA, bodyB,
                type switch
                {
                    ContactEventType.Began => SensorEventType.Enter,
                    ContactEventType.Ended => SensorEventType.Exit,
                    _ => SensorEventType.Stay,
                });
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, nameof(World));
    }
}
