namespace Axrone.Physics3D;

/// <summary>
/// Shared solver tuning: the linear slop inside which resting separation is
/// left alone, the fraction of the residual a position sweep removes, and the
/// per-sweep correction cap. One definition so contact and joint solvers push
/// with the same hand.
/// </summary>
internal static class SolverTuning
{
    /// <summary>Penetration allowance that never corrects; rests stay quiet.</summary>
    public const float LinearSlop = PhysicsConstants.LinearSlop;

    /// <summary>
    /// Fraction of the residual penetration removed by one position sweep. The
    /// pass re-measures depth from the live frames, so a full sweep lands the
    /// pair on the slop and the next sweep finds nothing to do.
    /// </summary>
    public const float PositionCorrectionScale = 1.0f;

    /// <summary>Largest position correction applied in one sweep.</summary>
    public const float MaxCorrection = PhysicsConstants.MaxLinearCorrection;

    public const float RelativeConditionEpsilon = 1e-5f;

    /// <summary>Approach speed above which restitution kicks in.</summary>
    public const float RestitutionThreshold = PhysicsConstants.VelocityThreshold;
}

/// <summary>
/// Sequential-impulse contact solver: per step it freezes the restitution
/// bias from the approach speed, then iterates normal clamping plus two-axis
/// Coulomb friction over every contact point, and finally pushes positions
/// apart against penetration re-measured from the live frames. Sleeping
/// bodies read as infinite mass, so a quiet stack never pays for motion it
/// does not have. All scratch lives in the loop; nothing allocates.
/// </summary>
public static class ContactSolver
{
    /// <summary>
    /// Freezes restitution biases from approach speeds and applies carried
    /// impulses to the velocities, so the iteration loop starts from last
    /// step's solution instead of zero. Call once per step before iterating.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void InitVelocityConstraints(BodyStore bodies, ShapeStore shapes, Span<Contact3D> contacts)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(shapes);

        for (int i = 0; i < contacts.Length; i++)
        {
            ref Contact3D contact = ref contacts[i];
            if (contact.IsSensor)
            {
                continue;
            }

            ref ShapeRecord recordA = ref shapes.Record(contact.ShapeA);
            ref ShapeRecord recordB = ref shapes.Record(contact.ShapeB);
            InitContact(bodies, ref contact, DefaultTuning(in recordA.Material, in recordB.Material));
        }
    }

    /// <summary>
    /// Same pass through a caller context: for every solid contact the context
    /// first supplies the combined tuning, receives it back mutated by the
    /// pre-solve hook, and the frozen restitution biases read the rewritten
    /// coefficients.
    /// </summary>
    /// <typeparam name="TSink">Sink implementing the pre-solve callback point.</typeparam>
    /// <typeparam name="TContext">Caller state the sink may read and write.</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void InitVelocityConstraints<TSink, TContext>(
        BodyStore bodies, ShapeStore shapes, Span<Contact3D> contacts, ref TSink sink, ref TContext solveContext)
        where TSink : struct, IContactSolveContext<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(shapes);

        for (int i = 0; i < contacts.Length; i++)
        {
            ref Contact3D contact = ref contacts[i];
            if (contact.IsSensor)
            {
                continue;
            }

            ContactTuning tuning = sink.Tune(in contact, ref solveContext);
            Manifold3D manifold = contact.Manifold;
            sink.PreSolve(ref contact, ref manifold, ref tuning, ref solveContext);
            contact.Manifold = manifold;
            InitContact(bodies, ref contact, tuning);
        }
    }

    /// <summary>
    /// Freezes the restitution biases of one contact from the pair tuning and
    /// applies the warm-start impulses carried in the manifold.
    /// </summary>
    private static void InitContact(BodyStore bodies, ref Contact3D contact, ContactTuning tuning)
    {
        Manifold3D manifold = contact.Manifold;

        ref BodyState stateA = ref bodies.Slot(contact.BodyA);
        ref BodyState stateB = ref bodies.Slot(contact.BodyB);

        bool awakeA = (stateA.Flags & BodyFlags.Awake) != 0;
        bool awakeB = (stateB.Flags & BodyFlags.Awake) != 0;
        float invMassA = awakeA ? stateA.InverseMass : 0.0f;
        float invMassB = awakeB ? stateB.InverseMass : 0.0f;
        Vec3 invIA = awakeA ? stateA.InverseInertia : Vec3.Zero;
        Vec3 invIB = awakeB ? stateB.InverseInertia : Vec3.Zero;

        Vec3 comA = stateA.Position + (stateA.Rotation * stateA.LocalCenter);
        Vec3 comB = stateB.Position + (stateB.Rotation * stateB.LocalCenter);

        BuildTangents(manifold.Normal, out Vec3 tangent1, out Vec3 tangent2);

        for (int p = 0; p < manifold.Count; p++)
        {
            ContactPoint3D point = manifold[p];
            Vec3 rA = point.PositionA - comA;
            Vec3 rB = point.PositionB - comB;

            Vec3 vA = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, rA);
            Vec3 vB = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, rB);
            float approach = Vec3.Dot(manifold.Normal, vA - vB);
            ContactPoint3D updated = point;
            updated.VelocityBias = approach < -tuning.RestitutionThreshold ? -tuning.Restitution * approach : 0.0f;
            manifold.SetPoint(p, updated);

            ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB,
                rA, rB, manifold.Normal, point.NormalImpulse);
            ApplyTangentImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB,
                rA, rB, tangent1, point.TangentImpulse1);
            ApplyTangentImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB,
                rA, rB, tangent2, point.TangentImpulse2);
        }

        contact.Manifold = manifold;
        contact.Tuning = tuning;
    }

    /// <summary>
    /// Reports the impulses accumulated on every solid contact through a
    /// caller context; call after the last velocity sweep of the step. The
    /// tangent slot carries the combined magnitude of the two friction channels.
    /// </summary>
    /// <typeparam name="TSink">Sink implementing the post-solve callback point.</typeparam>
    /// <typeparam name="TContext">Caller state handed to the sink.</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void ReportPostSolve<TSink, TContext>(
        Span<Contact3D> contacts, ref TSink sink, ref TContext solveContext)
        where TSink : struct, IContactSolveContext<Contact3D, Manifold3D, TContext>
        where TContext : allows ref struct
    {
        for (int i = 0; i < contacts.Length; i++)
        {
            ref readonly Contact3D contact = ref contacts[i];
            if (contact.IsSensor)
            {
                continue;
            }

            Manifold3D manifold = contact.Manifold;
            ContactImpulses impulses = new() { Count = manifold.Count, Phase = CollisionEventType.PostSolve };
            for (int p = 0; p < manifold.Count; p++)
            {
                ContactPoint3D point = manifold[p];
                impulses.WritePoint(p, point.NormalImpulse,
                    MathF.Sqrt((point.TangentImpulse1 * point.TangentImpulse1) + (point.TangentImpulse2 * point.TangentImpulse2)));
            }

            sink.PostSolve(in contact, in manifold, in impulses, ref solveContext);
        }
    }

    /// <summary>
    /// Combines two materials into the default tuning of their contact pair
    /// through each side's <see cref="CombineMode"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ContactTuning DefaultTuning(in PhysicsMaterial a, in PhysicsMaterial b)
    {
        float staticFriction = MaterialCombiner.CombineFriction(a.StaticFriction, b.StaticFriction, a.FrictionCombine, b.FrictionCombine);
        float dynamicFriction = MaterialCombiner.CombineFriction(a.DynamicFriction, b.DynamicFriction, a.FrictionCombine, b.FrictionCombine);
        float slideScale = a.StaticFriction > 0.0f ? dynamicFriction / a.StaticFriction : 1.0f;
        return new ContactTuning
        {
            Phase = CollisionEventType.PreSolve,
            Friction = staticFriction,
            Restitution = MaterialCombiner.CombineRestitution(a.Restitution, b.Restitution, a.RestitutionCombine, b.RestitutionCombine),
            RestitutionThreshold = SolverTuning.RestitutionThreshold,
            TangentSpeed = a.TangentSpeed - b.TangentSpeed,
            DynamicFriction = staticFriction * slideScale,
        };
    }

    /// <summary>
    /// Runs <paramref name="iterations"/> sweeps of normal plus friction
    /// impulses accumulated in place on the manifolds. Biases must be frozen
    /// by <see cref="InitVelocityConstraints"/> first.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void SolveVelocityPass(BodyStore bodies, ShapeStore shapes, Span<Contact3D> contacts, int iterations)
        => SolveVelocityPass(bodies, shapes, contacts, iterations, jobs: null, jobState: null);

    /// <summary>Runs <paramref name="iterations"/> velocity sweeps, optionally parallelized across disjoint islands.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void SolveVelocityPass(
        BodyStore bodies, ShapeStore shapes, Span<Contact3D> contacts, int iterations,
        PhysicsJobSystem? jobs, Solver3DJobState? jobState)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(shapes);

        if (iterations <= 0 || contacts.IsEmpty)
        {
            return;
        }

        if (iterations == 1)
        {
            for (int i = 0; i < contacts.Length; i++)
            {
                SolveContactVelocity(bodies, shapes, ref contacts[i]);
            }

            return;
        }

        VelocityConstraint3D[] rented = System.Buffers.ArrayPool<VelocityConstraint3D>.Shared.Rent(contacts.Length);
        try
        {
            int count = BuildVelocityConstraints(bodies, contacts, rented.AsSpan(0, contacts.Length));
            Span<VelocityConstraint3D> constraints = rented.AsSpan(0, count);

            if (jobs is not null && jobState is not null && count >= 128)
            {
                int slotCap = bodies.SlotCapacity;
                int[] parent = System.Buffers.ArrayPool<int>.Shared.Rent(slotCap);
                int[] rootToIsland = System.Buffers.ArrayPool<int>.Shared.Rent(slotCap);
                int[] itemIsland = System.Buffers.ArrayPool<int>.Shared.Rent(count);
                int[] islandOffsets = System.Buffers.ArrayPool<int>.Shared.Rent(count + 1);
                int[] ordered = System.Buffers.ArrayPool<int>.Shared.Rent(count);
                try
                {
                    InitUnionFind(parent, rootToIsland, slotCap);
                    for (int i = 0; i < count; i++)
                    {
                        ref readonly VelocityConstraint3D c = ref constraints[i];
                        if (c.InvMassA > 0.0f && c.InvMassB > 0.0f)
                        {
                            Union(parent, BodyStore.SlotOf(c.BodyA), BodyStore.SlotOf(c.BodyB));
                        }
                    }

                    int islandCount = 0;
                    for (int i = 0; i < count; i++)
                    {
                        ref readonly VelocityConstraint3D c = ref constraints[i];
                        int repSlot = c.InvMassA > 0.0f ? BodyStore.SlotOf(c.BodyA) : BodyStore.SlotOf(c.BodyB);
                        int root = FindRoot(parent, repSlot);
                        int isl = rootToIsland[root];
                        if (isl < 0)
                        {
                            isl = islandCount++;
                            rootToIsland[root] = isl;
                            islandOffsets[isl] = 0;
                        }

                        itemIsland[i] = isl;
                        islandOffsets[isl]++;
                    }

                    if (islandCount >= 2)
                    {
                        int running = 0;
                        for (int isl = 0; isl < islandCount; isl++)
                        {
                            int len = islandOffsets[isl];
                            islandOffsets[isl] = running;
                            running += len;
                        }
                        islandOffsets[islandCount] = running;

                        int[] cursor = System.Buffers.ArrayPool<int>.Shared.Rent(islandCount);
                        try
                        {
                            Array.Copy(islandOffsets, cursor, islandCount);
                            for (int i = 0; i < count; i++)
                            {
                                int isl = itemIsland[i];
                                ordered[cursor[isl]++] = i;
                            }
                        }
                        finally
                        {
                            System.Buffers.ArrayPool<int>.Shared.Return(cursor);
                        }

                        RunContactIslandsParallel(jobs, jobState, bodies, rented, islandOffsets, ordered, islandCount, iterations);

                        WriteBackVelocityImpulses(contacts, constraints);
                        return;
                    }
                }
                finally
                {
                    System.Buffers.ArrayPool<int>.Shared.Return(parent);
                    System.Buffers.ArrayPool<int>.Shared.Return(rootToIsland);
                    System.Buffers.ArrayPool<int>.Shared.Return(itemIsland);
                    System.Buffers.ArrayPool<int>.Shared.Return(islandOffsets);
                    System.Buffers.ArrayPool<int>.Shared.Return(ordered);
                }
            }

            for (int iteration = 0; iteration < iterations; iteration++)
            {
                for (int i = 0; i < constraints.Length; i++)
                {
                    SolveVelocityConstraint(bodies, ref constraints[i]);
                }
            }

            WriteBackVelocityImpulses(contacts, constraints);
        }
        finally
        {
            System.Buffers.ArrayPool<VelocityConstraint3D>.Shared.Return(rented);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunContactIslandsParallel(
        PhysicsJobSystem jobs, Solver3DJobState jobState,
        BodyStore bodies, VelocityConstraint3D[] rented, int[] islandOffsets, int[] ordered,
        int islandCount, int iterations)
    {
        int workers = Math.Min(jobs.WorkerCount, islandCount);
        int nextIsland = -1;
        System.Threading.Tasks.Parallel.For(0, workers, _ =>
        {
            while (true)
            {
                int isl = System.Threading.Interlocked.Increment(ref nextIsland);
                if (isl >= islandCount)
                {
                    break;
                }

                int start = islandOffsets[isl];
                int end = islandOffsets[isl + 1];
                for (int iter = 0; iter < iterations; iter++)
                {
                    for (int k = start; k < end; k++)
                    {
                        SolveVelocityConstraint(bodies, ref rented[ordered[k]]);
                    }
                }
            }
        });
    }

    internal static void InitUnionFind(int[] parent, int[] rootToIsland, int count)
    {
        for (int i = 0; i < count; i++)
        {
            parent[i] = i;
            rootToIsland[i] = -1;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FindRoot(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }

        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Union(int[] parent, int a, int b)
    {
        int ra = FindRoot(parent, a);
        int rb = FindRoot(parent, b);
        if (ra != rb)
        {
            parent[rb] = ra;
        }
    }

    private struct VelocityPoint3D
    {
        public Vec3 Ra;
        public Vec3 Rb;
        public Vec3 AngNormalA;
        public Vec3 AngNormalB;
        public Vec3 AngTan1A;
        public Vec3 AngTan1B;
        public Vec3 AngTan2A;
        public Vec3 AngTan2B;
        public float NormalMass;
        public float TangentMass1;
        public float TangentMass2;
        public float VelocityBias;
        public float NormalImpulse;
        public float TangentImpulse1;
        public float TangentImpulse2;
    }

    private struct VelocityConstraint3D
    {
        public int ContactIndex;
        public int SlotA;
        public int SlotB;
        public BodyId BodyA;
        public BodyId BodyB;
        public bool DynA;
        public bool DynB;
        public float InvMassA;
        public float InvMassB;
        public Vec3 Normal;
        public Vec3 Tangent1;
        public Vec3 Tangent2;
        public float Friction;
        public float SlideScale;
        public float TangentSpeed;
        public int PointCount;
        public bool UseBlock;
        public float K11;
        public float K22;
        public float K12;
        public float InvDet;
        public VelocityPoint3D P0;
        public VelocityPoint3D P1;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int BuildVelocityConstraints(
        BodyStore bodies,
        Span<Contact3D> contacts,
        Span<VelocityConstraint3D> constraints)
    {
        int count = 0;
        for (int i = 0; i < contacts.Length; i++)
        {
            ref readonly Contact3D contact = ref contacts[i];
            if (contact.IsSensor)
            {
                continue;
            }

            Manifold3D manifold = contact.Manifold;
            if (manifold.Count <= 0)
            {
                continue;
            }

            ref readonly BodyState stateA = ref bodies.Slot(contact.BodyA);
            ref readonly BodyState stateB = ref bodies.Slot(contact.BodyB);
            bool dynA = (stateA.Flags & BodyFlags.Awake) != 0 && stateA.Type == BodyType.Dynamic;
            bool dynB = (stateB.Flags & BodyFlags.Awake) != 0 && stateB.Type == BodyType.Dynamic;
            float invMassA = dynA ? stateA.InverseMass : 0.0f;
            float invMassB = dynB ? stateB.InverseMass : 0.0f;
            float invMassSum = invMassA + invMassB;
            Vec3 invIA = dynA ? stateA.InverseInertia : Vec3.Zero;
            Vec3 invIB = dynB ? stateB.InverseInertia : Vec3.Zero;
            Quat rotA = stateA.Rotation;
            Quat rotB = stateB.Rotation;
            Vec3 comA = stateA.Position + (rotA * stateA.LocalCenter);
            Vec3 comB = stateB.Position + (rotB * stateB.LocalCenter);

            Vec3 normal = manifold.Normal;
            BuildTangents(normal, out Vec3 tangent1, out Vec3 tangent2);

            float friction = contact.Tuning.Friction;
            float dynFriction = contact.Tuning.DynamicFriction;
            float slideScale = dynFriction > 0.0f && friction > 0.0f
                ? MathF.Min(dynFriction / friction, 1.0f)
                : 1.0f;

            ref VelocityConstraint3D c = ref constraints[count++];
            c.ContactIndex = i;
            c.SlotA = BodyStore.SlotOf(contact.BodyA);
            c.SlotB = BodyStore.SlotOf(contact.BodyB);
            c.BodyA = contact.BodyA;
            c.BodyB = contact.BodyB;
            c.DynA = dynA;
            c.DynB = dynB;
            c.InvMassA = invMassA;
            c.InvMassB = invMassB;
            c.Normal = normal;
            c.Tangent1 = tangent1;
            c.Tangent2 = tangent2;
            c.Friction = friction;
            c.SlideScale = slideScale;
            c.TangentSpeed = contact.Tuning.TangentSpeed;
            c.PointCount = manifold.Count;
            c.UseBlock = false;

            c.P0 = BuildVelocityPoint(
                manifold[0], comA, comB, normal, tangent1, tangent2,
                invMassSum, invIA, invIB, rotA, rotB, dynA, dynB,
                out Vec3 rnA0, out Vec3 rnB0);

            if (manifold.Count == 2)
            {
                c.P1 = BuildVelocityPoint(
                    manifold[1], comA, comB, normal, tangent1, tangent2,
                    invMassSum, invIA, invIB, rotA, rotB, dynA, dynB,
                    out Vec3 rnA1, out Vec3 rnB1);

                float k11 = invMassSum
                    + (dynA ? Vec3.Dot(rnA0, c.P0.AngNormalA) : 0.0f)
                    + (dynB ? Vec3.Dot(rnB0, c.P0.AngNormalB) : 0.0f);
                float k22 = invMassSum
                    + (dynA ? Vec3.Dot(rnA1, c.P1.AngNormalA) : 0.0f)
                    + (dynB ? Vec3.Dot(rnB1, c.P1.AngNormalB) : 0.0f);
                float k12 = invMassSum
                    + (dynA ? Vec3.Dot(rnA0, c.P1.AngNormalA) : 0.0f)
                    + (dynB ? Vec3.Dot(rnB0, c.P1.AngNormalB) : 0.0f);
                float det = (k11 * k22) - (k12 * k12);
                if (det > 0.0f && k11 > 0.0f && k22 > 0.0f)
                {
                    c.UseBlock = true;
                    c.K11 = k11;
                    c.K22 = k22;
                    c.K12 = k12;
                    c.InvDet = 1.0f / det;
                }
            }
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static VelocityPoint3D BuildVelocityPoint(
        in ContactPoint3D point,
        Vec3 comA, Vec3 comB,
        Vec3 normal, Vec3 tangent1, Vec3 tangent2,
        float invMassSum, Vec3 invIA, Vec3 invIB,
        Quat rotA, Quat rotB, bool dynA, bool dynB,
        out Vec3 rnA, out Vec3 rnB)
    {
        Vec3 rA = point.PositionA - comA;
        Vec3 rB = point.PositionB - comB;
        rnA = Vec3.Cross(rA, normal);
        rnB = Vec3.Cross(rB, normal);
        Vec3 angNormalA = dynA ? ApplyInverseInertia(rotA, invIA, rnA) : Vec3.Zero;
        Vec3 angNormalB = dynB ? ApplyInverseInertia(rotB, invIB, rnB) : Vec3.Zero;
        float kNormal = invMassSum
            + (dynA ? Vec3.Dot(rnA, angNormalA) : 0.0f)
            + (dynB ? Vec3.Dot(rnB, angNormalB) : 0.0f);

        Vec3 rt1A = Vec3.Cross(rA, tangent1);
        Vec3 rt1B = Vec3.Cross(rB, tangent1);
        Vec3 angTan1A = dynA ? ApplyInverseInertia(rotA, invIA, rt1A) : Vec3.Zero;
        Vec3 angTan1B = dynB ? ApplyInverseInertia(rotB, invIB, rt1B) : Vec3.Zero;
        float kTan1 = invMassSum
            + (dynA ? Vec3.Dot(rt1A, angTan1A) : 0.0f)
            + (dynB ? Vec3.Dot(rt1B, angTan1B) : 0.0f);

        Vec3 rt2A = Vec3.Cross(rA, tangent2);
        Vec3 rt2B = Vec3.Cross(rB, tangent2);
        Vec3 angTan2A = dynA ? ApplyInverseInertia(rotA, invIA, rt2A) : Vec3.Zero;
        Vec3 angTan2B = dynB ? ApplyInverseInertia(rotB, invIB, rt2B) : Vec3.Zero;
        float kTan2 = invMassSum
            + (dynA ? Vec3.Dot(rt2A, angTan2A) : 0.0f)
            + (dynB ? Vec3.Dot(rt2B, angTan2B) : 0.0f);

        return new VelocityPoint3D
        {
            Ra = rA,
            Rb = rB,
            AngNormalA = angNormalA,
            AngNormalB = angNormalB,
            AngTan1A = angTan1A,
            AngTan1B = angTan1B,
            AngTan2A = angTan2A,
            AngTan2B = angTan2B,
            NormalMass = kNormal > 0.0f ? 1.0f / kNormal : 0.0f,
            TangentMass1 = kTan1 > 0.0f ? 1.0f / kTan1 : 0.0f,
            TangentMass2 = kTan2 > 0.0f ? 1.0f / kTan2 : 0.0f,
            VelocityBias = point.VelocityBias,
            NormalImpulse = point.NormalImpulse,
            TangentImpulse1 = point.TangentImpulse1,
            TangentImpulse2 = point.TangentImpulse2,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void SolveVelocityConstraint(BodyStore bodies, ref VelocityConstraint3D c)
    {
        ref BodyState stateA = ref bodies.SlotByIndex(c.SlotA);
        ref BodyState stateB = ref bodies.SlotByIndex(c.SlotB);

        if (c.UseBlock)
        {
            SolveBlockNormalCached(ref stateA, ref stateB, ref c);
        }
        else
        {
            SolvePointNormalCached(ref stateA, ref stateB, ref c, ref c.P0);
            if (c.PointCount == 2)
            {
                SolvePointNormalCached(ref stateA, ref stateB, ref c, ref c.P1);
            }
        }

        SolvePointFrictionCached(ref stateA, ref stateB, ref c, ref c.P0);
        if (c.PointCount == 2)
        {
            SolvePointFrictionCached(ref stateA, ref stateB, ref c, ref c.P1);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void SolvePointNormalCached(
        ref BodyState stateA, ref BodyState stateB,
        ref VelocityConstraint3D c, ref VelocityPoint3D p)
    {
        Vec3 vA = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, p.Ra);
        Vec3 vB = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, p.Rb);
        float vn = Vec3.Dot(c.Normal, vA - vB);
        float lambda = p.NormalMass * (-(vn - p.VelocityBias));
        float newImpulse = MathF.Max(p.NormalImpulse + lambda, 0.0f);
        float delta = newImpulse - p.NormalImpulse;
        p.NormalImpulse = newImpulse;
        ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, p.AngNormalA, p.AngNormalB, delta);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void SolveBlockNormalCached(
        ref BodyState stateA, ref BodyState stateB,
        ref VelocityConstraint3D c)
    {
        Vec3 vA0 = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, c.P0.Ra);
        Vec3 vB0 = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, c.P0.Rb);
        Vec3 vA1 = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, c.P1.Ra);
        Vec3 vB1 = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, c.P1.Rb);

        float a1 = c.P0.NormalImpulse;
        float a2 = c.P1.NormalImpulse;
        float b1 = Vec3.Dot(c.Normal, vA0 - vB0) - c.P0.VelocityBias - ((c.K11 * a1) + (c.K12 * a2));
        float b2 = Vec3.Dot(c.Normal, vA1 - vB1) - c.P1.VelocityBias - ((c.K12 * a1) + (c.K22 * a2));

        float x1 = -((c.K22 * b1) - (c.K12 * b2)) * c.InvDet;
        float x2 = -((c.K11 * b2) - (c.K12 * b1)) * c.InvDet;
        if (x1 >= 0.0f && x2 >= 0.0f)
        {
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P0.AngNormalA, c.P0.AngNormalB, x1 - a1);
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P1.AngNormalA, c.P1.AngNormalB, x2 - a2);
            c.P0.NormalImpulse = x1;
            c.P1.NormalImpulse = x2;
            return;
        }

        x1 = -b1 / c.K11;
        float vn2 = (c.K12 * x1) + b2;
        if (x1 >= 0.0f && vn2 >= 0.0f)
        {
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P0.AngNormalA, c.P0.AngNormalB, x1 - a1);
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P1.AngNormalA, c.P1.AngNormalB, -a2);
            c.P0.NormalImpulse = x1;
            c.P1.NormalImpulse = 0.0f;
            return;
        }

        x2 = -b2 / c.K22;
        float vn1 = (c.K12 * x2) + b1;
        if (x2 >= 0.0f && vn1 >= 0.0f)
        {
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P0.AngNormalA, c.P0.AngNormalB, -a1);
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P1.AngNormalA, c.P1.AngNormalB, x2 - a2);
            c.P0.NormalImpulse = 0.0f;
            c.P1.NormalImpulse = x2;
            return;
        }

        if (b1 >= 0.0f && b2 >= 0.0f)
        {
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P0.AngNormalA, c.P0.AngNormalB, -a1);
            ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Normal, c.P1.AngNormalA, c.P1.AngNormalB, -a2);
            c.P0.NormalImpulse = 0.0f;
            c.P1.NormalImpulse = 0.0f;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void SolvePointFrictionCached(
        ref BodyState stateA, ref BodyState stateB,
        ref VelocityConstraint3D c, ref VelocityPoint3D p)
    {
        float maxFriction = c.Friction * p.NormalImpulse;

        Vec3 vA = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, p.Ra);
        Vec3 vB = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, p.Rb);
        float vt1 = Vec3.Dot(c.Tangent1, vA - vB) + c.TangentSpeed;
        float newImpulse1 = Math.Clamp(p.TangentImpulse1 - (p.TangentMass1 * vt1 * c.SlideScale), -maxFriction, maxFriction);
        float delta1 = newImpulse1 - p.TangentImpulse1;
        p.TangentImpulse1 = newImpulse1;
        ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Tangent1, p.AngTan1A, p.AngTan1B, delta1);

        vA = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, p.Ra);
        vB = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, p.Rb);
        float vt2 = Vec3.Dot(c.Tangent2, vA - vB);
        float newImpulse2 = Math.Clamp(p.TangentImpulse2 - (p.TangentMass2 * vt2 * c.SlideScale), -maxFriction, maxFriction);
        float delta2 = newImpulse2 - p.TangentImpulse2;
        p.TangentImpulse2 = newImpulse2;
        ApplyPrecomputedImpulse(ref stateA, ref stateB, c.DynA, c.DynB, c.InvMassA, c.InvMassB, c.Tangent2, p.AngTan2A, p.AngTan2B, delta2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void ApplyPrecomputedImpulse(
        ref BodyState stateA, ref BodyState stateB,
        bool dynA, bool dynB, float invMassA, float invMassB,
        Vec3 axis, Vec3 angA, Vec3 angB, float delta)
    {
        if (dynA)
        {
            stateA.LinearVelocity += axis * (delta * invMassA);
            stateA.AngularVelocity += angA * delta;
        }

        if (dynB)
        {
            stateB.LinearVelocity -= axis * (delta * invMassB);
            stateB.AngularVelocity -= angB * delta;
        }
    }

    private static void WriteBackVelocityImpulses(Span<Contact3D> contacts, Span<VelocityConstraint3D> constraints)
    {
        for (int i = 0; i < constraints.Length; i++)
        {
            ref readonly VelocityConstraint3D c = ref constraints[i];
            Manifold3D manifold = contacts[c.ContactIndex].Manifold;
            ContactPoint3D p0 = manifold[0];
            p0.NormalImpulse = c.P0.NormalImpulse;
            p0.TangentImpulse1 = c.P0.TangentImpulse1;
            p0.TangentImpulse2 = c.P0.TangentImpulse2;
            manifold.SetPoint(0, p0);

            if (c.PointCount == 2)
            {
                ContactPoint3D p1 = manifold[1];
                p1.NormalImpulse = c.P1.NormalImpulse;
                p1.TangentImpulse1 = c.P1.TangentImpulse1;
                p1.TangentImpulse2 = c.P1.TangentImpulse2;
                manifold.SetPoint(1, p1);
            }

            contacts[c.ContactIndex].Manifold = manifold;
        }
    }

    /// <summary>
    /// Runs the velocity pass: biases frozen from approach speeds, then
    /// <paramref name="iterations"/> sweeps of normal plus friction impulses
    /// accumulated in place on the manifolds.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void SolveVelocity(BodyStore bodies, ShapeStore shapes, Span<Contact3D> contacts, int iterations)
    {
        InitVelocityConstraints(bodies, shapes, contacts);
        SolveVelocityPass(bodies, shapes, contacts, iterations);
    }

    /// <summary>
    /// Runs one position sweep of residual correction over penetrated points,
    /// each witness resolved through the frame its body carries now.
    /// Separations inside the linear slop are left alone so resting contact
    /// never jitters.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void SolvePositionPass(BodyStore bodies, Span<Contact3D> contacts)
    {
        ArgumentNullException.ThrowIfNull(bodies);

        Span<PositionGeometry3D> window = stackalloc PositionGeometry3D[PositionGeometryWindow.MaxContacts * PositionGeometryWindow.PointsPerContact];
        for (int start = 0; start < contacts.Length; start += PositionGeometryWindow.MaxContacts)
        {
            int length = Math.Min(PositionGeometryWindow.MaxContacts, contacts.Length - start);
            Span<Contact3D> slice = contacts.Slice(start, length);
            Span<PositionGeometry3D> geometry = window.Slice(0, length * PositionGeometryWindow.PointsPerContact);
            PositionGeometryWindow.Capture(bodies, slice, geometry);
            SolvePositionSweep(bodies, slice, geometry);
        }
    }

    /// <summary>
    /// Runs the position pass: <paramref name="iterations"/> sweeps of residual
    /// correction over the geometry captured once for the pass, so every sweep
    /// measures the corrections its predecessors already applied instead of
    /// replaying the narrowphase snapshot.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void SolvePositions(BodyStore bodies, Span<Contact3D> contacts, int iterations)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        if (iterations <= 0)
        {
            return;
        }

        Span<PositionGeometry3D> window = stackalloc PositionGeometry3D[PositionGeometryWindow.MaxContacts * PositionGeometryWindow.PointsPerContact];
        for (int start = 0; start < contacts.Length; start += PositionGeometryWindow.MaxContacts)
        {
            int length = Math.Min(PositionGeometryWindow.MaxContacts, contacts.Length - start);
            Span<Contact3D> slice = contacts.Slice(start, length);
            Span<PositionGeometry3D> geometry = window.Slice(0, length * PositionGeometryWindow.PointsPerContact);
            PositionGeometryWindow.Capture(bodies, slice, geometry);

            for (int iteration = 0; iteration < iterations; iteration++)
            {
                SolvePositionSweep(bodies, slice, geometry);
            }
        }
    }

    /// <summary>Applies a world inverse-inertia transform: R * (D * (R' * v)).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static Vec3 ApplyInverseInertia(Quat rotation, Vec3 diagonal, Vec3 vector)
    {
        Vec3 local = rotation.Conjugate() * vector;
        return rotation * (local * diagonal);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void SolveContactVelocity(BodyStore bodies, ShapeStore shapes, ref Contact3D contact)
    {
        if (contact.IsSensor)
        {
            return;
        }

        ref BodyState stateA = ref bodies.Slot(contact.BodyA);
        ref BodyState stateB = ref bodies.Slot(contact.BodyB);

        bool awakeA = (stateA.Flags & BodyFlags.Awake) != 0;
        bool awakeB = (stateB.Flags & BodyFlags.Awake) != 0;

        float invMassA = awakeA ? stateA.InverseMass : 0.0f;
        float invMassB = awakeB ? stateB.InverseMass : 0.0f;
        Vec3 invIA = awakeA ? stateA.InverseInertia : Vec3.Zero;
        Vec3 invIB = awakeB ? stateB.InverseInertia : Vec3.Zero;

        ref ContactTuning tuning = ref contact.Tuning;

        Manifold3D manifold = contact.Manifold;
        Vec3 normal = manifold.Normal;
        BuildTangents(normal, out Vec3 tangent1, out Vec3 tangent2);

        Vec3 comA = stateA.Position + (stateA.Rotation * stateA.LocalCenter);
        Vec3 comB = stateB.Position + (stateB.Rotation * stateB.LocalCenter);

        if (manifold.Count == 2)
        {
            SolveBlockNormal(
                ref stateA, ref stateB, awakeA, awakeB,
                invMassA, invMassB, invIA, invIB,
                comA, comB, ref manifold);
        }
        else
        {
            for (int p = 0; p < manifold.Count; p++)
            {
                SolvePointNormal(
                    ref stateA, ref stateB, awakeA, awakeB,
                    invMassA, invMassB, invIA, invIB,
                    comA, comB, ref manifold, p);
            }
        }

        for (int p = 0; p < manifold.Count; p++)
        {
            SolvePointFriction(
                ref stateA, ref stateB, awakeA, awakeB,
                invMassA, invMassB, invIA, invIB,
                comA, comB, normal, tangent1, in tuning, ref manifold, p, channel: 0);
            SolvePointFriction(
                ref stateA, ref stateB, awakeA, awakeB,
                invMassA, invMassB, invIA, invIB,
                comA, comB, normal, tangent2, in tuning, ref manifold, p, channel: 1);
        }

        contact.Manifold = manifold;
    }

    /// <summary>Builds two orthonormal tangents around a unit normal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static void BuildTangents(Vec3 normal, out Vec3 tangent1, out Vec3 tangent2)
    {
        Vec3 reference = MathF.Abs(normal.Y) < 0.99f ? new Vec3(0.0f, 1.0f, 0.0f) : new Vec3(1.0f, 0.0f, 0.0f);
        tangent1 = Vec3.Normalize(Vec3.Cross(normal, reference));
        tangent2 = Vec3.Cross(normal, tangent1);
    }

    /// <summary>Sequential normal impulse for one point with non-negative clamping.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void SolvePointNormal(
        ref BodyState stateA, ref BodyState stateB, bool awakeA, bool awakeB,
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Vec3 comA, Vec3 comB, ref Manifold3D manifold, int p)
    {
        ContactPoint3D point = manifold[p];
        Vec3 normal = manifold.Normal;
        Vec3 rA = point.PositionA - comA;
        Vec3 rB = point.PositionB - comB;

        float normalMass = ComputeNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA, rB, normal);

        Vec3 vA = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, rA);
        Vec3 vB = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, rB);
        float vn = Vec3.Dot(normal, vA - vB);

        float lambda = normalMass * (-(vn - point.VelocityBias));
        float newImpulse = MathF.Max(point.NormalImpulse + lambda, 0.0f);
        float delta = newImpulse - point.NormalImpulse;

        ContactPoint3D updated = point;
        updated.NormalImpulse = newImpulse;
        manifold.SetPoint(p, updated);

        ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA, rB, normal, delta);
    }

    /// <summary>
    /// Two-point block solve: the coupled 2x2 normal system solved at once
    /// with total-enumeration clamping, so face contacts converge in one
    /// sweep instead of geometrically over many.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void SolveBlockNormal(
        ref BodyState stateA, ref BodyState stateB, bool awakeA, bool awakeB,
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Vec3 comA, Vec3 comB, ref Manifold3D manifold)
    {
        Vec3 normal = manifold.Normal;
        ContactPoint3D p0 = manifold[0];
        ContactPoint3D p1 = manifold[1];

        Vec3 rA0 = p0.PositionA - comA;
        Vec3 rB0 = p0.PositionB - comB;
        Vec3 rA1 = p1.PositionA - comA;
        Vec3 rB1 = p1.PositionB - comB;

        float k11 = FullNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA0, rB0, rA0, rB0, normal);
        float k22 = FullNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA1, rB1, rA1, rB1, normal);
        float k12 = FullNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA0, rB0, rA1, rB1, normal);

        float det = (k11 * k22) - (k12 * k12);
        if (det <= 0.0f || k11 <= 0.0f || k22 <= 0.0f)
        {
            SolvePointNormal(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, comA, comB, ref manifold, 0);
            SolvePointNormal(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, comA, comB, ref manifold, 1);
            return;
        }

        float invDet = 1.0f / det;

        Vec3 vA0 = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, rA0);
        Vec3 vB0 = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, rB0);
        Vec3 vA1 = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, rA1);
        Vec3 vB1 = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, rB1);

        float a1 = p0.NormalImpulse;
        float a2 = p1.NormalImpulse;
        float b1 = Vec3.Dot(normal, vA0 - vB0) - p0.VelocityBias - ((k11 * a1) + (k12 * a2));
        float b2 = Vec3.Dot(normal, vA1 - vB1) - p1.VelocityBias - ((k12 * a1) + (k22 * a2));

        for (; ; )
        {
            float x1 = -((k22 * b1) - (k12 * b2)) * invDet;
            float x2 = -((k11 * b2) - (k12 * b1)) * invDet;
            if (x1 >= 0.0f && x2 >= 0.0f)
            {
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA0, rB0, normal, x1 - a1);
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA1, rB1, normal, x2 - a2);
                SetImpulses(ref manifold, 0, x1, p0);
                SetImpulses(ref manifold, 1, x2, p1);
                break;
            }

            x1 = -b1 / k11;
            float vn2 = (k12 * x1) + b2;
            if (x1 >= 0.0f && vn2 >= 0.0f)
            {
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA0, rB0, normal, x1 - a1);
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA1, rB1, normal, 0.0f - a2);
                SetImpulses(ref manifold, 0, x1, p0);
                SetImpulses(ref manifold, 1, 0.0f, p1);
                break;
            }

            x2 = -b2 / k22;
            float vn1 = (k12 * x2) + b1;
            if (x2 >= 0.0f && vn1 >= 0.0f)
            {
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA0, rB0, normal, 0.0f - a1);
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA1, rB1, normal, x2 - a2);
                SetImpulses(ref manifold, 0, 0.0f, p0);
                SetImpulses(ref manifold, 1, x2, p1);
                break;
            }

            if (b1 >= 0.0f && b2 >= 0.0f)
            {
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA0, rB0, normal, 0.0f - a1);
                ApplyNormalImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA1, rB1, normal, 0.0f - a2);
                SetImpulses(ref manifold, 0, 0.0f, p0);
                SetImpulses(ref manifold, 1, 0.0f, p1);
            }

            break;
        }
    }

    /// <summary>Sequential Coulomb friction for one tangent channel with cone clamping.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void SolvePointFriction(
        ref BodyState stateA, ref BodyState stateB, bool awakeA, bool awakeB,
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Vec3 comA, Vec3 comB, Vec3 normal, Vec3 tangent, in ContactTuning tuning, ref Manifold3D manifold, int p, int channel)
    {
        ContactPoint3D point = manifold[p];
        Vec3 rA = point.PositionA - comA;
        Vec3 rB = point.PositionB - comB;

        Vec3 rtA = Vec3.Cross(rA, tangent);
        Vec3 rtB = Vec3.Cross(rB, tangent);
        float tangentMass = ComputeTangentMass(invMassA, invMassB, invIA, invIB,
            stateA.Rotation, stateB.Rotation, rtA, rtB);

        Vec3 vA = stateA.LinearVelocity + Vec3.Cross(stateA.AngularVelocity, rA);
        Vec3 vB = stateB.LinearVelocity + Vec3.Cross(stateB.AngularVelocity, rB);
        float vt = Vec3.Dot(tangent, vA - vB) + (channel == 0 ? tuning.TangentSpeed : 0.0f);

        float stored = channel == 0 ? point.TangentImpulse1 : point.TangentImpulse2;
        float friction = tuning.Friction;
        float slideScale = tuning.DynamicFriction > 0.0f && friction > 0.0f
            ? MathF.Min(tuning.DynamicFriction / friction, 1.0f)
            : 1.0f;
        float maxFriction = friction * point.NormalImpulse;
        float newImpulse = Math.Clamp(stored - (tangentMass * vt * slideScale), -maxFriction, maxFriction);
        float delta = newImpulse - stored;

        ContactPoint3D updated = point;
        if (channel == 0)
        {
            updated.TangentImpulse1 = newImpulse;
        }
        else
        {
            updated.TangentImpulse2 = newImpulse;
        }

        manifold.SetPoint(p, updated);

        ApplyTangentImpulse(ref stateA, ref stateB, awakeA, awakeB, invMassA, invMassB, invIA, invIB, rA, rB, tangent, delta);
    }

    /// <summary>Effective mass of one point along the normal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static float ComputeNormalMass(
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Quat rotA, Quat rotB, Vec3 rA, Vec3 rB, Vec3 normal)
    {
        Vec3 rnA = Vec3.Cross(rA, normal);
        Vec3 rnB = Vec3.Cross(rB, normal);
        float k = invMassA + invMassB
            + Vec3.Dot(rnA, ApplyInverseInertia(rotA, invIA, rnA))
            + Vec3.Dot(rnB, ApplyInverseInertia(rotB, invIB, rnB));
        return k > 0.0f ? 1.0f / k : 0.0f;
    }

    /// <summary>
    /// Effective mass of one point along a tangent. Guarded like the normal
    /// row: a sleeping pair over scenery has no movable surface at all, and an
    /// unguarded reciprocal would turn its zero sliding speed into NaN.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static float ComputeTangentMass(
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Quat rotA, Quat rotB, Vec3 rtA, Vec3 rtB)
    {
        float k = invMassA + invMassB
            + Vec3.Dot(rtA, ApplyInverseInertia(rotA, invIA, rtA))
            + Vec3.Dot(rtB, ApplyInverseInertia(rotB, invIB, rtB));
        return k > 0.0f ? 1.0f / k : 0.0f;
    }

    /// <summary>Coupled effective mass between two points along the normal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static float FullNormalMass(
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Quat rotA, Quat rotB, Vec3 rA0, Vec3 rB0, Vec3 rA1, Vec3 rB1, Vec3 normal)
    {
        Vec3 rnA0 = Vec3.Cross(rA0, normal);
        Vec3 rnB0 = Vec3.Cross(rB0, normal);
        Vec3 rnA1 = Vec3.Cross(rA1, normal);
        Vec3 rnB1 = Vec3.Cross(rB1, normal);
        return invMassA + invMassB
            + Vec3.Dot(rnA0, ApplyInverseInertia(rotA, invIA, rnA1))
            + Vec3.Dot(rnB0, ApplyInverseInertia(rotB, invIB, rnB1));
    }

    /// <summary>
    /// Applies a normal impulse; the normal points from B toward A. Only
    /// dynamic bodies are written: scenery and script-driven bodies carry the
    /// awake flag yet react with infinite mass, so a flag test alone would let
    /// a degenerate row write straight through them.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static void ApplyNormalImpulse(
        ref BodyState stateA, ref BodyState stateB, bool awakeA, bool awakeB,
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Vec3 rA, Vec3 rB, Vec3 normal, float delta)
    {
        if (awakeA && stateA.Type == BodyType.Dynamic)
        {
            stateA.LinearVelocity += normal * (delta * invMassA);
            stateA.AngularVelocity += ApplyInverseInertia(stateA.Rotation, invIA, Vec3.Cross(rA, normal) * delta);
        }

        if (awakeB && stateB.Type == BodyType.Dynamic)
        {
            stateB.LinearVelocity -= normal * (delta * invMassB);
            stateB.AngularVelocity -= ApplyInverseInertia(stateB.Rotation, invIB, Vec3.Cross(rB, normal) * delta);
        }
    }

    /// <summary>Applies a tangent impulse to dynamic bodies only.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static void ApplyTangentImpulse(
        ref BodyState stateA, ref BodyState stateB, bool awakeA, bool awakeB,
        float invMassA, float invMassB, Vec3 invIA, Vec3 invIB,
        Vec3 rA, Vec3 rB, Vec3 tangent, float delta)
    {
        if (awakeA && stateA.Type == BodyType.Dynamic)
        {
            stateA.LinearVelocity += tangent * (delta * invMassA);
            stateA.AngularVelocity += ApplyInverseInertia(stateA.Rotation, invIA, Vec3.Cross(rA, tangent) * delta);
        }

        if (awakeB && stateB.Type == BodyType.Dynamic)
        {
            stateB.LinearVelocity -= tangent * (delta * invMassB);
            stateB.AngularVelocity -= ApplyInverseInertia(stateB.Rotation, invIB, Vec3.Cross(rB, tangent) * delta);
        }
    }

    /// <summary>Rewrites the normal impulse of a block-solved point, keeping friction channels.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SetImpulses(ref Manifold3D manifold, int index, float normalImpulse, ContactPoint3D source)
    {
        ContactPoint3D updated = source;
        updated.NormalImpulse = normalImpulse;
        manifold.SetPoint(index, updated);
    }

    /// <summary>Rotates an orientation by a small correction vector; zero spin is a no-op.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static Quat RotateBy(Quat rotation, Vec3 spin)
    {
        float angle = spin.Length();
        if (angle <= 1e-12f)
        {
            return rotation;
        }

        return (Quat.CreateFromAxisAngle(spin / angle, angle) * rotation).Normalize();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void SolvePositionSweep(BodyStore bodies, Span<Contact3D> contacts, Span<PositionGeometry3D> geometry)
    {
        for (int i = 0; i < contacts.Length; i++)
        {
            SolveContactPosition(bodies, ref contacts[i], geometry.Slice(i * PositionGeometryWindow.PointsPerContact));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void SolveContactPosition(BodyStore bodies, ref Contact3D contact, Span<PositionGeometry3D> geometry)
    {
        if (contact.IsSensor)
        {
            return;
        }

        Manifold3D manifold = contact.Manifold;
        if (manifold.Count == 0)
        {
            return;
        }

        ref BodyState stateA = ref bodies.Slot(contact.BodyA);
        ref BodyState stateB = ref bodies.Slot(contact.BodyB);

        bool awakeA = (stateA.Flags & BodyFlags.Awake) != 0;
        bool awakeB = (stateB.Flags & BodyFlags.Awake) != 0;
        if (!awakeA && !awakeB)
        {
            return;
        }

        float invMassA = awakeA ? stateA.InverseMass : 0.0f;
        float invMassB = awakeB ? stateB.InverseMass : 0.0f;
        Vec3 invIA = awakeA ? stateA.InverseInertia : Vec3.Zero;
        Vec3 invIB = awakeB ? stateB.InverseInertia : Vec3.Zero;

        Vec3 normal = manifold.Normal;
        var frameA = new RigidTransform3D(stateA.Position, stateA.Rotation);
        var frameB = new RigidTransform3D(stateB.Position, stateB.Rotation);
        Vec3 comA = stateA.Position + (stateA.Rotation * stateA.LocalCenter);
        Vec3 comB = stateB.Position + (stateB.Rotation * stateB.LocalCenter);

        ref readonly PositionGeometry3D first = ref geometry[0];
        Vec3 witnessA0 = first.ResolveA(frameA);
        Vec3 witnessB0 = first.ResolveB(frameB);
        Vec3 rA0 = witnessA0 - comA;
        Vec3 rB0 = witnessB0 - comB;
        float k11 = FullNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA0, rB0, rA0, rB0, normal);
        if (k11 <= 0.0f)
        {
            return;
        }

        float target0 = Target(first, normal, witnessA0, witnessB0);
        float push0 = target0 / k11;
        float push1 = 0.0f;
        Vec3 rnA0 = Vec3.Cross(rA0, normal);
        Vec3 rnB0 = Vec3.Cross(rB0, normal);
        Vec3 rA1 = Vec3.Zero;
        Vec3 rB1 = Vec3.Zero;
        Vec3 rnA1 = Vec3.Zero;
        Vec3 rnB1 = Vec3.Zero;

        if (manifold.Count > 1)
        {
            ref readonly PositionGeometry3D second = ref geometry[1];
            Vec3 witnessA1 = second.ResolveA(frameA);
            Vec3 witnessB1 = second.ResolveB(frameB);
            rA1 = witnessA1 - comA;
            rB1 = witnessB1 - comB;
            float k22 = FullNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA1, rB1, rA1, rB1, normal);
            float k12 = FullNormalMass(invMassA, invMassB, invIA, invIB, stateA.Rotation, stateB.Rotation, rA0, rB0, rA1, rB1, normal);
            float target1 = Target(second, normal, witnessA1, witnessB1);
            float det = (k11 * k22) - (k12 * k12);
            if (det <= (k11 * k22 * SolverTuning.RelativeConditionEpsilon) || k22 <= 0.0f)
            {
                push1 = k22 > 0.0f ? target1 / k22 : 0.0f;
            }
            else
            {
                float coupled0 = ((k22 * target0) - (k12 * target1)) / det;
                float coupled1 = ((k11 * target1) - (k12 * target0)) / det;
                if (coupled0 >= 0.0f && coupled1 >= 0.0f)
                {
                    push0 = coupled0;
                    push1 = coupled1;
                }
                else if (coupled0 > 0.0f)
                {
                    push0 = target0 / k11;
                    push1 = 0.0f;
                }
                else if (coupled1 > 0.0f)
                {
                    push0 = 0.0f;
                    push1 = target1 / k22;
                }
                else
                {
                    push0 = 0.0f;
                    push1 = 0.0f;
                }
            }

            rnA1 = Vec3.Cross(rA1, normal);
            rnB1 = Vec3.Cross(rB1, normal);
        }

        if (push0 == 0.0f && push1 == 0.0f)
        {
            return;
        }

        Vec3 momentA = (rnA0 * push0) + (rnA1 * push1);
        Vec3 momentB = (rnB0 * push0) + (rnB1 * push1);
        float massSum = invMassA + invMassB;
        float push = push0 + push1;

        if (manifold.Count > 1 && massSum > 0.0f)
        {
            Vec3 droppedA = ChordComponent(momentA, rA0 - rA1);
            Vec3 droppedB = ChordComponent(momentB, rB0 - rB1);
            float lost = Vec3.Dot(ApplyInverseInertia(stateA.Rotation, invIA, droppedA), rnA0)
                + Vec3.Dot(ApplyInverseInertia(stateB.Rotation, invIB, droppedB), rnB0);
            push += lost / massSum;
            momentA -= droppedA;
            momentB -= droppedB;
        }

        if (massSum > 0.0f)
        {
            float correction = push * massSum;
            float capped = Math.Clamp(correction, -SolverTuning.MaxCorrection, SolverTuning.MaxCorrection);
            if (capped != correction && correction != 0.0f)
            {
                float scale = capped / correction;
                push *= scale;
                momentA *= scale;
                momentB *= scale;
            }

            Vec3 linearA = normal * (push * invMassA);
            Vec3 linearB = normal * (-push * invMassB);
            bool bounded = false;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Quat nextA = RotateBy(stateA.Rotation, ApplyInverseInertia(stateA.Rotation, invIA, momentA));
                Quat nextB = RotateBy(stateB.Rotation, ApplyInverseInertia(stateB.Rotation, invIB, momentB) * -1.0f);
                float gain0 = MeasureWitnessGain(stateA.Position, stateA.Rotation, first.LocalA, linearA, nextA,
                    stateB.Position, stateB.Rotation, first.LocalB, linearB, nextB, normal);
                float gain1 = 0.0f;
                if (manifold.Count > 1)
                {
                    gain1 = MeasureWitnessGain(stateA.Position, stateA.Rotation, geometry[1].LocalA, linearA, nextA,
                        stateB.Position, stateB.Rotation, geometry[1].LocalB, linearB, nextB, normal);
                }

                float worst = MathF.Max(MathF.Abs(gain0), MathF.Abs(gain1));
                if (float.IsFinite(worst) && worst <= SolverTuning.MaxCorrection)
                {
                    bounded = true;
                    break;
                }

                if (!float.IsFinite(worst) || worst <= 0.0f)
                {
                    break;
                }

                float witnessScale = SolverTuning.MaxCorrection / worst;
                push *= witnessScale;
                momentA *= witnessScale;
                momentB *= witnessScale;
                linearA = normal * (push * invMassA);
                linearB = normal * (-push * invMassB);
            }

            if (!bounded)
            {
                push = 0.0f;
                momentA = Vec3.Zero;
                momentB = Vec3.Zero;
            }
        }

        if (awakeA && stateA.Type == BodyType.Dynamic)
        {
            stateA.Position += normal * (push * invMassA);
            Vec3 spinA = ApplyInverseInertia(stateA.Rotation, invIA, momentA);
            stateA.Rotation = RotateBy(stateA.Rotation, spinA);
        }

        if (awakeB && stateB.Type == BodyType.Dynamic)
        {
            stateB.Position -= normal * (push * invMassB);
            Vec3 spinB = ApplyInverseInertia(stateB.Rotation, invIB, momentB);
            stateB.Rotation = RotateBy(stateB.Rotation, spinB * -1.0f);
        }
    }

    /// <summary>Component of a couple along the witness chord; zero when the chord has no direction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static Vec3 ChordComponent(Vec3 couple, Vec3 chord)
    {
        float lengthSq = chord.LengthSquared();
        if (lengthSq <= 1e-12f)
        {
            return Vec3.Zero;
        }

        return chord * (Vec3.Dot(couple, chord) / lengthSq);
    }

    /// <summary>Distance the pair must gain along the normal before one point rests inside the slop.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static float MeasureWitnessGain(
        Vec3 positionA, Quat rotationA, Vec3 localA, Vec3 linearA, Quat nextRotationA,
        Vec3 positionB, Quat rotationB, Vec3 localB, Vec3 linearB, Quat nextRotationB,
        Vec3 normal)
    {
        Vec3 beforeA = positionA + (rotationA * localA);
        Vec3 beforeB = positionB + (rotationB * localB);
        Vec3 afterA = positionA + linearA + (nextRotationA * localA);
        Vec3 afterB = positionB + linearB + (nextRotationB * localB);
        return Vec3.Dot(normal, (afterA - afterB) - (beforeA - beforeB));
    }

    private static float Target(in PositionGeometry3D point, Vec3 normal, Vec3 witnessA, Vec3 witnessB) =>
        -Math.Clamp(
            SolverTuning.PositionCorrectionScale * (point.ResolveSeparation(normal, witnessA, witnessB) + SolverTuning.LinearSlop),
            -SolverTuning.MaxCorrection, 0.0f);
}
