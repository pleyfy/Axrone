namespace Axrone.Animation.Tests;

using Axrone.Numeric.Soa;

/// <summary>
/// Regression tests for the findings of the animation package audit. Each test
/// pins one silent-corruption or crash path that used to pass unnoticed.
/// </summary>
public class AuditRegressionTests
{
    private static Rig OneBone() => new(new RigId("one"), [
        new BoneInfo { Name = "root", ParentIndex = -1 },
    ]);

    private static Rig TwoBone() => new(new RigId("two"), [
        new BoneInfo { Name = "root", ParentIndex = -1 },
        new BoneInfo { Name = "child", ParentIndex = 0 },
    ]);

    private static ParameterStore EmptyParams() =>
        new(Array.Empty<KeyValuePair<string, ParameterType>>());

    private static AnimationChannel Translation(int bone, float[] times, float[] values) =>
        new(bone, ChannelTarget.Translation, InterpolationMode.Linear, times, values);

    [Fact]
    public void MotionMatchingDatabase_ResetsFrameBetweenClips()
    {
        Rig rig = TwoBone();
        var movingRoot = new AnimationClip(new ClipId("root-moving"), 1.0f, [
            Translation(0, [0.0f, 1.0f], [10.0f, 0.0f, 0.0f, 10.0f, 0.0f, 0.0f]),
        ]);
        var otherBone = new AnimationClip(new ClipId("other-bone"), 1.0f, [
            Translation(1, [0.0f, 1.0f], [1.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f]),
        ]);

        MotionMatchingDatabase database = MotionMatchingDatabase.Build(rig, [movingRoot, otherBone], 0.5f);

        bool sawOtherClip = false;
        foreach (MotionMatchCandidate candidate in database.Candidates)
        {
            if (candidate.ClipIndex != 1)
            {
                continue;
            }

            sawOtherClip = true;
            candidate.TrajectoryPos.Should().Be(Vec3.Zero, "the second clip never animates the root");
        }

        sawOtherClip.Should().BeTrue();
    }

    [Fact]
    public void StreamingScheduler_TruncatedSpanLeavesChunksSchedulable()
    {
        var scheduler = new StreamingScheduler();
        var clip = new ClipId("clip");
        (ClipId Clip, float Time, float Weight)[] activities = [(clip, 0.0f, 1.0f)];

        var small = new ChunkRequest[1];
        scheduler.Schedule(activities, chunkDuration: 1.0f, preloadWindow: 1.5f, small).Should().Be(1);

        var larger = new ChunkRequest[2];
        int written = scheduler.Schedule(activities, chunkDuration: 1.0f, preloadWindow: 1.5f, larger);

        written.Should().Be(1, "the preload chunk must still be schedulable after truncation");
        larger[0].IsPreload.Should().BeTrue();
        larger[0].Key.Version.Should().Be(1);
    }

    [Fact]
    public void CurveStore_DefaultIsAnEmptyNoOp()
    {
        CurveStore store = default;

        store.Count.Should().Be(0);
        store.IsEmpty.Should().BeTrue();
        Action clear = () => store.Clear();
        clear.Should().NotThrow();
        Action write = () => store.Write(new CurveId("missing"), 1.0f);
        write.Should().Throw<AnimationException>()
            .Where(e => e.Code == AnimationErrorCode.ResolutionCurveNotFound);
    }

    [Fact]
    public void FastMath_Clamp01MapsNaNToZero()
    {
        FastMath.Clamp01(float.NaN).Should().Be(0.0f);
        FastMath.Clamp01(-1.0f).Should().Be(0.0f);
        FastMath.Clamp01(2.0f).Should().Be(1.0f);
        FastMath.Clamp01(0.25f).Should().Be(0.25f);
    }

    [Fact]
    public void LayerWeight_NaNIsSanitized()
    {
        var machine = new StateMachineInstance(
            [new AnimationState(new StateId("idle"), new ClipMotionNode(new AnimationClip(new ClipId("c"), 1.0f, [
                Translation(0, [0.0f, 1.0f], [0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f]),
            ])))],
            [],
            0);

        var layer = new AnimationLayer(new LayerId("l"), machine) { Weight = float.NaN };
        layer.Weight.Should().Be(0.0f);
    }

    [Fact]
    public void Clip_RejectsDuplicateTracks()
    {
        Action build = () =>
        {
            _ = new AnimationClip(new ClipId("dup"), 1.0f, [
                Translation(0, [0.0f, 1.0f], new float[6]),
                Translation(0, [0.0f, 1.0f], new float[6]),
            ]);
        };

        build.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationClipDuplicateTrack);
    }

    [Fact]
    public void Clip_RejectsDuplicateCurveChannels()
    {
        var curve = new CurveId("morph");
        Action build = () =>
        {
            _ = new AnimationClip(new ClipId("dup-curve"), 1.0f, [
                new AnimationChannel(-1, ChannelTarget.Curve, InterpolationMode.Linear, [0.0f, 1.0f], [0.0f, 1.0f], curve),
                new AnimationChannel(-1, ChannelTarget.Curve, InterpolationMode.Linear, [0.0f, 1.0f], [0.0f, 1.0f], curve),
            ]);
        };

        build.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationClipDuplicateTrack);
    }

    [Fact]
    public void AnimationFrame_CopyFromRejectsBoneCountMismatch()
    {
        var small = new AnimationFrame(1, null);
        var large = new AnimationFrame(2, null);

        Action copy = () => small.CopyFrom(large);
        copy.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationClipMismatch);
    }

    [Fact]
    public void AnimationFrame_NullCurveLayoutMeansNoCurves()
    {
        var frame = new AnimationFrame(1, null);
        frame.Curves.IsEmpty.Should().BeTrue();

        var arena = new FrameArena(1, null, capacity: 2);
        arena.Alloc().Curves.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void ClipNode_RebindsCurvesWhenTheLayoutChanges()
    {
        var morph = new CurveId("morph");
        var clip = new AnimationClip(new ClipId("curve"), 1.0f, [
            new AnimationChannel(-1, ChannelTarget.Curve, InterpolationMode.Linear, [0.0f, 1.0f], [3.0f, 3.0f], morph),
        ]);
        var firstLayout = new CurveLayout(new Dictionary<CurveId, int> { [morph] = 0 });
        var secondLayout = new CurveLayout(new Dictionary<CurveId, int> { [new CurveId("other")] = 0 });

        var node = new ClipMotionNode(clip);
        node.Bind(new MotionBindingContext(null, firstLayout, OneBone()));
        var firstFrame = new AnimationFrame(1, firstLayout);
        var arena = new FrameArena(1, firstLayout, capacity: 2);
        node.Evaluate(0.0f, firstFrame, arena, OneBone(), EmptyParams(), 0);
        firstFrame.Curves.AsSpan()[0].Should().Be(3.0f);

        node.Bind(new MotionBindingContext(null, secondLayout, OneBone()));
        var secondFrame = new AnimationFrame(1, secondLayout);
        Action sample = () => node.Evaluate(0.0f, secondFrame, arena, OneBone(), EmptyParams(), 0);

        sample.Should().Throw<AnimationException>()
            .Where(e => e.Code == AnimationErrorCode.ResolutionCurveNotFound);
        secondFrame.Curves.AsSpan()[0].Should().Be(0.0f, "the stale slot must not be reused");
    }

    [Fact]
    public void Clip_RebuildChannelsPublishesARevision()
    {
        var clip = new AnimationClip(new ClipId("stream"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);
        clip.ChannelRevision.Should().Be(0);
        clip.Channels.Length.Should().Be(1);

        clip.RebuildChannels([
            Translation(0, [0.0f, 1.0f], new float[6]),
            Translation(1, [0.0f, 1.0f], new float[6]),
        ]);

        clip.ChannelRevision.Should().Be(1);
        clip.Channels.Length.Should().Be(2);
    }

    [Fact]
    public void StateMachines_SharingAGraphDoNotShareConditionHandles()
    {
        Rig rig = TwoBone();
        var idleClip = new AnimationClip(new ClipId("idle"), 1.0f, [
            Translation(1, [0.0f, 1.0f], [0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f]),
        ]);
        var runClip = new AnimationClip(new ClipId("run"), 1.0f, [
            Translation(1, [0.0f, 1.0f], [10.0f, 0.0f, 0.0f, 10.0f, 0.0f, 0.0f]),
        ]);
        AnimationState[] states =
        [
            new(new StateId("idle"), new ClipMotionNode(idleClip),
                [new StateTransition(1, 0.1f, [new ParameterCondition("speed", ConditionOperator.GreaterThan, 5.0f)])]),
            new(new StateId("run"), new ClipMotionNode(runClip)),
        ];

        var firstStore = new ParameterStore(new KeyValuePair<string, ParameterType>[]
        {
            new("speed", ParameterType.Float),
            new("hp", ParameterType.Float),
        });
        var secondStore = new ParameterStore(new KeyValuePair<string, ParameterType>[]
        {
            new("hp", ParameterType.Float),
            new("speed", ParameterType.Float),
        });

        var first = new StateMachineInstance(states, [], 0);
        var second = new StateMachineInstance(states, [], 0);
        first.Bind(new MotionBindingContext(firstStore, null, rig));
        second.Bind(new MotionBindingContext(secondStore, null, rig));

        firstStore.SetFloat("speed", 10.0f);
        secondStore.SetFloat("speed", 10.0f);
        var events = new List<ClipEvent>();
        first.Update(1.0f / 60.0f, firstStore, events, 1.0f);
        second.Update(1.0f / 60.0f, secondStore, events, 1.0f);

        first.HasActiveTransition.Should().BeTrue();
        second.HasActiveTransition.Should().BeTrue();
    }

    [Fact]
    public void AnimationMask_DefaultIsUnmaskedAndEqualityIsContentBased()
    {
        AnimationMask @default = default;
        @default.IsUnmasked.Should().BeTrue();
        @default.IsEnabled(1234).Should().BeTrue();

        var first = new AnimationMask(65, enableAll: true);
        var second = new AnimationMask(65, enableAll: true);
        first.Equals(second).Should().BeTrue();
        first.Equals(new AnimationMask(65, enableAll: false)).Should().BeFalse();
    }

    [Fact]
    public void Rig_EmptyBoneNameUsesItsOwnErrorCode()
    {
        Action build = () => _ = new Rig(new RigId("r"), [new BoneInfo { Name = "", ParentIndex = -1 }]);
        build.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationRigEmptyBoneName);
    }

    [Fact]
    public void ParameterStore_VersionAdvancesOnValueChangesOnly()
    {
        var store = new ParameterStore(new KeyValuePair<string, ParameterType>[]
        {
            new("speed", ParameterType.Float),
            new("fire", ParameterType.Trigger),
        });

        int initial = store.Version;
        store.SetFloat("speed", 1.0f);
        store.Version.Should().BeGreaterThan(initial);

        int afterSet = store.Version;
        store.ClearTriggers();
        store.Version.Should().Be(afterSet, "frame-boundary trigger clears must not invalidate duration caches");

        store.SetFloat("speed", 1.0f);
        store.Version.Should().Be(afterSet, "rewriting the same value must not invalidate duration caches either");

        store.SetFloat("speed", 2.0f);
        store.Version.Should().Be(afterSet + 1);
    }

    [Fact]
    public void Blend1D_DurationCacheInvalidatesOnParameterChange()
    {
        var shortClip = new AnimationClip(new ClipId("short"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);
        var longClip = new AnimationClip(new ClipId("long"), 3.0f, [
            Translation(0, [0.0f, 3.0f], new float[6]),
        ]);
        var node = new Blend1DMotionNode("speed", [
            (0.0f, new ClipMotionNode(shortClip)),
            (1.0f, new ClipMotionNode(longClip)),
        ]);
        var store = new ParameterStore(new KeyValuePair<string, ParameterType>[]
        {
            new("speed", ParameterType.Float),
        });

        store.SetFloat("speed", 0.0f);
        node.GetDuration(store).Should().Be(1.0f);

        store.SetFloat("speed", 1.0f);
        node.GetDuration(store).Should().Be(3.0f, "the cached duration must follow the parameter version");
    }

    [Fact]
    public void Blend1D_DurationCacheIsKeyedToTheParameterStore()
    {
        var shortClip = new AnimationClip(new ClipId("short"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);
        var longClip = new AnimationClip(new ClipId("long"), 3.0f, [
            Translation(0, [0.0f, 3.0f], new float[6]),
        ]);
        var node = new Blend1DMotionNode("speed", [
            (0.0f, new ClipMotionNode(shortClip)),
            (1.0f, new ClipMotionNode(longClip)),
        ]);

        ParameterStore NewStore(float speed)
        {
            var store = new ParameterStore(new KeyValuePair<string, ParameterType>[]
            {
                new("speed", ParameterType.Float),
            });
            store.SetFloat("speed", 999.0f);
            store.SetFloat("speed", speed);
            return store;
        }

        ParameterStore first = NewStore(0.0f);
        node.GetDuration(first).Should().Be(1.0f);

        // A fresh store is back at the same version number; the cache must not
        // confuse the two stores just because their counters coincide.
        ParameterStore second = NewStore(1.0f);
        second.Version.Should().Be(first.Version);
        node.GetDuration(second).Should().Be(3.0f);

        node.Bind(new MotionBindingContext(first, null, null));
        node.GetDuration(first).Should().Be(1.0f);
        node.Bind(new MotionBindingContext(second, null, null));
        node.GetDuration(second).Should().Be(3.0f, "rebinding must drop the previous store's cached duration");
    }

    [Fact]
    public void ChunkCodec_RejectsOversizedPayload()
    {
        var oversized = new byte[ChunkCodec.MaxPayloadBytes + 1];
        Action decode = () => ChunkCodec.Decode(oversized);
        decode.Should().Throw<StreamingException>()
            .Where(e => e.Code == AnimationErrorCode.StreamingChunkIncompatible);
    }

    [Fact]
    public void ChunkCodec_ReplaceRangeKeepsKeysOutsideTheWindow()
    {
        var baseClip = new AnimationClip(new ClipId("base"), 3.0f, [
            Translation(0, [0.0f, 1.0f, 2.0f, 3.0f], new float[12]),
        ]);
        var payload = new ChunkPayloadDto
        {
            ClipId = "base",
            MergeMode = (byte)MergeMode.ReplaceRange,
            StartTime = 1.0f,
            EndTime = 2.0f,
            Duration = 3.0f,
            Tracks =
            [
                new ChunkTrackDto
                {
                    BoneIndex = 0,
                    Target = (byte)ChannelTarget.Translation,
                    Interpolation = (byte)InterpolationMode.Linear,
                    KeyTimes = [1.5f],
                    KeyValues = [9.0f, 9.0f, 9.0f],
                },
            ],
        };

        AnimationChannel[] merged = ChunkCodec.Merge(baseClip, payload, MergeMode.ReplaceRange);

        merged.Should().ContainSingle();
        merged[0].KeyTimes.ToArray().Should().Equal(0.0f, 1.5f, 3.0f);
    }

    [Fact]
    public void BlendWeightedFrames_RejectsFrameWeightCountMismatch()
    {
        var target = new AnimationFrame(1, null);
        AnimationFrame[] frames = [new AnimationFrame(1, null)];
        float[] weights = [1.0f, 0.5f];

        Action blend = () => BlendingKernels.BlendWeightedFrames(target, frames, weights, OneBone());
        blend.Should().Throw<AnimationException>();
    }

    [Fact]
    public void StreamingScheduler_ResetAllClearsState()
    {
        var scheduler = new StreamingScheduler();
        var clip = new ClipId("clip");
        (ClipId, float, float)[] activities = [(clip, 0.0f, 1.0f)];
        var destination = new ChunkRequest[1];

        scheduler.Schedule(activities, 1.0f, 0.0f, destination).Should().Be(1);
        scheduler.Schedule(activities, 1.0f, 0.0f, destination).Should().Be(0);

        scheduler.ResetAll();
        scheduler.Schedule(activities, 1.0f, 0.0f, destination).Should().Be(1);
    }

    [Fact]
    public async Task ChunkCodec_DecodeAsyncRejectsOversizedNonSeekableStreams()
    {
        // Leading whitespace keeps the reader consuming instead of failing on
        // the first byte, so the decode must stop when the cap is exceeded.
        byte[] data = new byte[ChunkCodec.MaxPayloadBytes + 16];
        data.AsSpan().Fill((byte)' ');
        data[^2] = (byte)'{';
        data[^1] = (byte)'}';
        var oversized = new NonSeekableReadStream(data);

        Func<Task> decode = async () => await ChunkCodec.DecodeAsync(oversized);
        await decode.Should().ThrowAsync<StreamingException>()
            .Where(e => e.Code == AnimationErrorCode.StreamingChunkIncompatible);
    }

    private sealed class NonSeekableReadStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => _inner.Read(buffer);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ChunkCodec_DecodeAsyncHonorsCancellation()
    {
        using var stream = new MemoryStream([123, 125]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        Func<Task> decode = async () => await ChunkCodec.DecodeAsync(stream, cts.Token);
        await decode.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void BlendWeightedFrames_RejectsBoneCountMismatch()
    {
        var target = new AnimationFrame(1, null);
        AnimationFrame[] frames = [new AnimationFrame(2, null)];
        float[] weights = [1.0f];

        Action blend = () => BlendingKernels.BlendWeightedFrames(target, frames, weights, TwoBone());
        blend.Should().Throw<AnimationException>();
    }

    [Fact]
    public void MotionNodes_RejectReentrantEvaluation()
    {
        var node = new ReentrantMotionNode();
        var frame = new AnimationFrame(1, null);
        var arena = new FrameArena(1, null, capacity: 2);

        Action evaluate = () => node.Evaluate(0.0f, frame, arena, OneBone(), EmptyParams(), 0);

        evaluate.Should().Throw<AnimationException>()
            .Where(e => e.Code == AnimationErrorCode.EvaluationReentrancy);
    }

    [Fact]
    public async Task ChunkStreamLoader_LoadsAndMarksChunkLoaded()
    {
        var scheduler = new StreamingScheduler();
        var clip = new ClipId("clip");
        var key = new ChunkKey(clip, 0);
        var source = new FakeChunkSource();
        var loader = new ChunkStreamLoader(source, scheduler, maxAttempts: 2, baseDelay: TimeSpan.Zero);
        var request = new ChunkRequest(0.0f, 1.0f, false, key);

        ChunkPayloadDto? payload = await loader.LoadAsync(request);

        payload.Should().NotBeNull();
        payload!.Tracks.Should().BeEmpty();
        source.Calls.Should().Be(1);
        scheduler.GetStatus(key).Should().Be(ChunkStatus.Loaded);
    }

    [Fact]
    public async Task ChunkStreamLoader_RetriesTransientFailures()
    {
        var scheduler = new StreamingScheduler();
        var clip = new ClipId("clip");
        var key = new ChunkKey(clip, 0);
        var source = new FakeChunkSource(new TimeoutException("a"), new TimeoutException("b"));
        var loader = new ChunkStreamLoader(source, scheduler, maxAttempts: 3, baseDelay: TimeSpan.Zero);
        var request = new ChunkRequest(0.0f, 1.0f, false, key);

        ChunkPayloadDto? payload = await loader.LoadAsync(request);

        payload.Should().NotBeNull();
        source.Calls.Should().Be(3);
        scheduler.GetStatus(key).Should().Be(ChunkStatus.Loaded);
    }

    [Fact]
    public async Task ChunkStreamLoader_RetriesSourceSideCancellation()
    {
        var scheduler = new StreamingScheduler();
        var clip = new ClipId("clip");
        var key = new ChunkKey(clip, 0);
        var source = new FakeChunkSource(new OperationCanceledException("source-side timeout"));
        var loader = new ChunkStreamLoader(source, scheduler, maxAttempts: 2, baseDelay: TimeSpan.Zero);
        var request = new ChunkRequest(0.0f, 1.0f, false, key);

        ChunkPayloadDto? payload = await loader.LoadAsync(request);

        payload.Should().NotBeNull();
        source.Calls.Should().Be(2);
        scheduler.GetStatus(key).Should().Be(ChunkStatus.Loaded);
    }

    [Fact]
    public async Task ChunkStreamLoader_MarksFailedAfterExhaustingAttempts()
    {
        var scheduler = new StreamingScheduler();
        var clip = new ClipId("clip");
        var key = new ChunkKey(clip, 0);
        var source = new FakeChunkSource(new TimeoutException("a"), new TimeoutException("b"));
        var loader = new ChunkStreamLoader(source, scheduler, maxAttempts: 2, baseDelay: TimeSpan.Zero);
        var request = new ChunkRequest(0.0f, 1.0f, false, key);

        ChunkPayloadDto? payload = await loader.LoadAsync(request);

        payload.Should().BeNull();
        source.Calls.Should().Be(2);
        scheduler.GetStatus(key).Should().Be(ChunkStatus.Failed);
    }

    [Fact]
    public void StreamingScheduler_EvictClipRemovesOnlyThatClipsChunks()
    {
        var scheduler = new StreamingScheduler();
        var clipA = new ClipId("a");
        var clipB = new ClipId("b");
        (ClipId, float, float)[] activities = [(clipA, 0.0f, 1.0f), (clipB, 0.0f, 1.0f)];
        var destination = new ChunkRequest[4];
        scheduler.Schedule(activities, 1.0f, 0.0f, destination).Should().Be(2);

        scheduler.EvictClip(clipA).Should().Be(1);

        scheduler.TrackedChunkCount.Should().Be(1);
        scheduler.GetStatus(new ChunkKey(clipA, 0)).Should().Be(ChunkStatus.Unrequested);
        scheduler.GetStatus(new ChunkKey(clipB, 0)).Should().Be(ChunkStatus.Requested);
    }

    [Fact]
    public void MotionMatchingIndex_MatchesLinearSearchExactly()
    {
        var random = new Lcg(1234);
        MotionMatchCandidate[] candidates = new MotionMatchCandidate[513];
        for (int i = 0; i < candidates.Length; i++)
        {
            var position = new Vec3(random.NextFloat(-10.0f, 10.0f), 0.0f, random.NextFloat(-10.0f, 10.0f));
            var facing = new Vec3(random.NextFloat(-1.0f, 1.0f), 0.0f, random.NextFloat(-1.0f, 1.0f));
            HashSet<string>? tags = i % 3 == 0 ? new HashSet<string> { "walk" } : i % 3 == 1 ? new HashSet<string> { "run" } : null;
            candidates[i] = new MotionMatchCandidate(i % 7, i * 0.1f, position, facing, tags, random.NextFloat(-1.0f, 1.0f));
        }

        var index = new MotionMatchingIndex(candidates);
        for (int q = 0; q < 200; q++)
        {
            var query = new MotionMatchQuery(
                new Vec3(random.NextFloat(-15.0f, 15.0f), 0.0f, random.NextFloat(-15.0f, 15.0f)),
                new Vec3(random.NextFloat(-1.0f, 1.0f), 0.0f, random.NextFloat(-1.0f, 1.0f)),
                ContinuityBias: q % 2 == 0 ? 1.5f : 0.0f,
                ContinuityClipIndex: q % 7,
                RequiredTags: q % 5 == 0 ? new HashSet<string> { "walk" } : null,
                ExcludedTags: q % 5 == 1 ? new HashSet<string> { "run" } : null);

            int expected = MotionMatching.Search(query, candidates, out float expectedScore);
            int actual = index.Search(query, out float actualScore);

            actual.Should().Be(expected);
            actualScore.Should().Be(expectedScore);
        }
    }

    [Fact]
    public void MotionMatchingIndex_SearchKMatchesLinearSearchK()
    {
        var random = new Lcg(4242);
        MotionMatchCandidate[] candidates = new MotionMatchCandidate[257];
        for (int i = 0; i < candidates.Length; i++)
        {
            var position = new Vec3(random.NextFloat(-10.0f, 10.0f), 0.0f, random.NextFloat(-10.0f, 10.0f));
            var facing = new Vec3(random.NextFloat(-1.0f, 1.0f), 0.0f, random.NextFloat(-1.0f, 1.0f));
            HashSet<string>? tags = i % 3 == 0 ? new HashSet<string> { "walk" } : null;
            candidates[i] = new MotionMatchCandidate(i % 5, i * 0.1f, position, facing, tags, random.NextFloat(-1.0f, 1.0f));
        }

        var index = new MotionMatchingIndex(candidates);
        Span<int> expectedIndices = stackalloc int[8];
        Span<float> expectedScores = stackalloc float[8];
        Span<int> actualIndices = stackalloc int[8];
        Span<float> actualScores = stackalloc float[8];

        for (int q = 0; q < 100; q++)
        {
            var query = new MotionMatchQuery(
                new Vec3(random.NextFloat(-15.0f, 15.0f), 0.0f, random.NextFloat(-15.0f, 15.0f)),
                new Vec3(random.NextFloat(-1.0f, 1.0f), 0.0f, random.NextFloat(-1.0f, 1.0f)),
                ContinuityBias: q % 2 == 0 ? 1.5f : 0.0f,
                ContinuityClipIndex: q % 5,
                RequiredTags: q % 4 == 0 ? new HashSet<string> { "walk" } : null);

            int expectedCount = MotionMatching.SearchK(query, candidates, expectedIndices, expectedScores);
            int actualCount = index.SearchK(query, actualIndices, actualScores);

            actualCount.Should().Be(expectedCount);
            actualIndices[..actualCount].ToArray().Should().Equal(expectedIndices[..expectedCount].ToArray());
            actualScores[..actualCount].ToArray().Should().Equal(expectedScores[..expectedCount].ToArray());
        }
    }

    [Fact]
    public void MotionMatchingIndex_SearchKBreaksTiesByCandidateIndex()
    {
        MotionMatchCandidate[] candidates =
        [
            new MotionMatchCandidate(0, 0.0f, Vec3.Zero, Vec3.UnitZ, null),
            new MotionMatchCandidate(0, 0.0f, Vec3.UnitX, Vec3.UnitZ, null),
            new MotionMatchCandidate(0, 0.0f, Vec3.Zero, Vec3.UnitZ, null),
            new MotionMatchCandidate(0, 0.0f, Vec3.Zero, Vec3.UnitZ, null),
            new MotionMatchCandidate(0, 0.0f, new Vec3(9.0f, 0.0f, 9.0f), Vec3.UnitZ, null),
        ];
        var index = new MotionMatchingIndex(candidates);
        var query = new MotionMatchQuery(Vec3.Zero, Vec3.UnitZ, ContinuityBias: 0.0f, ContinuityClipIndex: -1);
        Span<int> indices = stackalloc int[3];
        Span<float> scores = stackalloc float[3];

        int count = index.SearchK(query, indices, scores);

        count.Should().Be(3);
        indices[..count].ToArray().Should().Equal([0, 2, 3], "equal scores resolve to the lowest candidate indices");
    }

    [Fact]
    public void MotionMatchingIndex_HandlesEmptyAndSingleCandidateSets()
    {
        var empty = new MotionMatchingIndex([]);
        empty.Search(new MotionMatchQuery(Vec3.Zero, Vec3.UnitZ, ContinuityBias: 0.0f, ContinuityClipIndex: -1), out float emptyScore).Should().Be(-1);
        emptyScore.Should().Be(float.MaxValue);

        MotionMatchCandidate[] single = [new MotionMatchCandidate(0, 0.0f, Vec3.Zero, Vec3.UnitZ, null)];
        var index = new MotionMatchingIndex(single);
        index.Search(new MotionMatchQuery(Vec3.Zero, Vec3.UnitZ, ContinuityBias: 0.0f, ContinuityClipIndex: -1), out float score).Should().Be(0);
        score.Should().Be(0.0f);
    }

    /// <summary>Deterministic LCG so the property tests are reproducible and analyzer-clean.</summary>
    private sealed class Lcg(uint seed)
    {
        private uint _state = seed;

        public uint NextUInt()
        {
            _state = (_state * 1664525u) + 1013904223u;
            return _state;
        }

        public float NextFloat(float min, float max) => min + ((max - min) * (NextUInt() / (float)uint.MaxValue));
    }

    [Fact]
    public async Task Clip_ConcurrentSampleAndRebuildKeepSnapshotsConsistent()
    {
        var clip = new AnimationClip(new ClipId("race"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);
        using var cts = new CancellationTokenSource();
        Exception? failure = null;

        Task sampler = Task.Run(() =>
        {
            try
            {
                var frame = new AnimationFrame(2, null);
                while (!cts.IsCancellationRequested)
                {
                    clip.Sample(0.5f, frame, isLooping: true);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                cts.Cancel();
            }
        });

        Task rebuilder = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < 2000 && !cts.IsCancellationRequested; i++)
                {
                    clip.RebuildChannels(i % 2 == 0
                        ? [Translation(0, [0.0f, 1.0f], new float[6]), Translation(1, [0.0f, 1.0f], new float[6])]
                        : [Translation(0, [0.0f, 1.0f], new float[6])]);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                cts.Cancel();
            }
        });

        await Task.WhenAll(sampler, rebuilder);
        failure.Should().BeNull();
    }

    [Fact]
    public void ChannelSampling_MatchesTheLinearReference()
    {
        var random = new Lcg(99);
        Span<float> output = stackalloc float[3];
        for (int iteration = 0; iteration < 100; iteration++)
        {
            int keyCount = 2 + (int)(random.NextUInt() % 8);
            float[] times = new float[keyCount];
            float time = 0.0f;
            for (int k = 0; k < keyCount; k++)
            {
                time += 0.1f + random.NextFloat(0.0f, 1.0f);
                times[k] = time;
            }

            float[] values = new float[keyCount * 3];
            for (int v = 0; v < values.Length; v++)
            {
                values[v] = random.NextFloat(-5.0f, 5.0f);
            }

            var channel = new AnimationChannel(0, ChannelTarget.Translation, InterpolationMode.Linear, times, values);
            float sampleTime = random.NextFloat(0.0f, times[^1]);
            channel.Sample(sampleTime, output);

            for (int component = 0; component < 3; component++)
            {
                output[component].Should().BeApproximately(
                    LinearReference(times, values, 3, component, sampleTime),
                    1e-5f);
            }
        }
    }

    [Fact]
    public void FastSlerp_StaysUnitLengthAndCloseToTheExactSlerp()
    {
        var random = new Lcg(7);
        float worstComponent = 0.0f;
        for (int i = 0; i < 200; i++)
        {
            Quat a = RandomUnitQuat(random);
            Quat b = RandomUnitQuat(random);
            float t = random.NextFloat(0.0f, 1.0f);

            Quat fast = FastMath.Slerp(a, b, t);
            float lengthSq = (fast.X * fast.X) + (fast.Y * fast.Y) + (fast.Z * fast.Z) + (fast.W * fast.W);
            lengthSq.Should().BeApproximately(1.0f, 1e-4f);

            Quat exact = Quat.Slerp(a, b, t);
            worstComponent = MathF.Max(worstComponent, MathF.Abs(fast.X - exact.X));
            worstComponent = MathF.Max(worstComponent, MathF.Abs(fast.Y - exact.Y));
            worstComponent = MathF.Max(worstComponent, MathF.Abs(fast.Z - exact.Z));
            worstComponent = MathF.Max(worstComponent, MathF.Abs(fast.W - exact.W));
        }

        worstComponent.Should().BeLessThan(1e-4f, "the fast slerp is an approximation of the exact numeric one");
    }

    private static float LinearReference(ReadOnlySpan<float> times, ReadOnlySpan<float> values, int stride, int component, float t)
    {
        if (t <= times[0])
        {
            return values[component];
        }

        if (t >= times[^1])
        {
            return values[((times.Length - 1) * stride) + component];
        }

        int index = 0;
        while (index < times.Length - 1 && times[index + 1] < t)
        {
            index++;
        }

        float span = times[index + 1] - times[index];
        float factor = span > 0.0f ? (t - times[index]) / span : 0.0f;
        float from = values[(index * stride) + component];
        float to = values[((index + 1) * stride) + component];
        return from + ((to - from) * factor);
    }

    private static Quat RandomUnitQuat(Lcg random)
    {
        var q = new Quat(
            random.NextFloat(-1.0f, 1.0f),
            random.NextFloat(-1.0f, 1.0f),
            random.NextFloat(-1.0f, 1.0f),
            random.NextFloat(-1.0f, 1.0f));
        float lengthSq = (q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W);
        if (lengthSq < 1e-6f)
        {
            return Quat.Identity;
        }

        float inv = 1.0f / MathF.Sqrt(lengthSq);
        return new Quat(q.X * inv, q.Y * inv, q.Z * inv, q.W * inv);
    }

    [Fact]
    public void HotPaths_DoNotAllocateInSteadyState()
    {
        var clip = new AnimationClip(new ClipId("alloc"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
            new AnimationChannel(1, ChannelTarget.Rotation, InterpolationMode.Linear, [0.0f, 1.0f], new float[8]),
        ]);
        var frame = new AnimationFrame(2, null);
        for (int i = 0; i < 10; i++)
        {
            clip.Sample(0.5f, frame);
        }

        long beforeSample = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            clip.Sample(0.5f, frame);
        }

        long afterSample = GC.GetAllocatedBytesForCurrentThread();
        (afterSample - beforeSample).Should().Be(0, "clip sampling must not allocate once warm");

        var scheduler = new StreamingScheduler();
        var clipId = new ClipId("stream");
        (ClipId, float, float)[] activities = [(clipId, 0.0f, 1.0f)];
        var destination = new ChunkRequest[2];
        scheduler.Schedule(activities, 1.0f, 0.0f, destination);

        long beforeSchedule = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            scheduler.Schedule(activities, 1.0f, 0.0f, destination);
        }

        long afterSchedule = GC.GetAllocatedBytesForCurrentThread();
        (afterSchedule - beforeSchedule).Should().Be(0, "steady-state scheduling must not allocate");

        MotionMatchCandidate[] candidates = [
            new MotionMatchCandidate(0, 0.0f, Vec3.Zero, Vec3.UnitZ, null),
            new MotionMatchCandidate(1, 0.0f, new Vec3(5.0f, 0.0f, 5.0f), Vec3.UnitZ, null),
        ];
        var index = new MotionMatchingIndex(candidates);
        var query = new MotionMatchQuery(new Vec3(1.0f, 0.0f, 1.0f), Vec3.UnitZ, ContinuityBias: 0.5f, ContinuityClipIndex: 0);
        index.Search(query, out _);

        long beforeSearch = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            index.Search(query, out _);
        }

        long afterSearch = GC.GetAllocatedBytesForCurrentThread();
        (afterSearch - beforeSearch).Should().Be(0, "indexed matching must not allocate");
    }

    private sealed class FakeChunkSource : IChunkSource
    {
        private static readonly byte[] s_payload =
            "{\"Version\":1,\"ClipId\":\"clip\",\"MergeMode\":0,\"StartTime\":0,\"EndTime\":1,\"Duration\":1,\"Tracks\":[]}"u8.ToArray();

        private readonly Queue<Exception?> _failures;

        public FakeChunkSource(params Exception?[] failures) => _failures = new Queue<Exception?>(failures);

        public int Calls { get; private set; }

        public ValueTask<ReadOnlyMemory<byte>> LoadAsync(ChunkKey key, CancellationToken cancellationToken)
        {
            Calls++;
            if (_failures.Count > 0 && _failures.Dequeue() is { } failure)
            {
                return ValueTask.FromException<ReadOnlyMemory<byte>>(failure);
            }

            return ValueTask.FromResult<ReadOnlyMemory<byte>>(s_payload);
        }
    }

    [Fact]
    public void Blend2DFreeform_SkipsChildrenOutsideTheContainingTriangle()
    {
        static ClipMotionNode CornerClip(string id, float marker)
        {
            var clip = new AnimationClip(new ClipId(id), 1.0f, [
                Translation(0, [0.0f], [marker, 0.0f, 0.0f]),
            ]);
            return new ClipMotionNode(clip);
        }

        // The fourth corner's clip writes a bone the rig does not have, so
        // evaluating it throws. At (0.1, 0.1) it sits outside the containing
        // triangle and must carry zero weight — it may never be sampled.
        var poisonClip = new AnimationClip(new ClipId("outside"), 1.0f, [
            Translation(99, [0.0f], [999.0f, 0.0f, 0.0f]),
        ]);

        var node = new Blend2DMotionNode("x", "y", [
            (new Vec2(0.0f, 0.0f), CornerClip("c0", 0.0f)),
            (new Vec2(1.0f, 0.0f), CornerClip("c1", 1.0f)),
            (new Vec2(0.0f, 1.0f), CornerClip("c2", 2.0f)),
            (new Vec2(1.0f, 1.0f), new ClipMotionNode(poisonClip)),
        ], Blend2DMode.Freeform);

        var store = new ParameterStore(new KeyValuePair<string, ParameterType>[]
        {
            new("x", ParameterType.Float),
            new("y", ParameterType.Float),
        });
        store.SetFloat("x", 0.1f);
        store.SetFloat("y", 0.1f);

        var frame = new AnimationFrame(1, null);
        var arena = new FrameArena(1, null, capacity: 8);

        Action evaluate = () => node.Evaluate(0.0f, frame, arena, OneBone(), store, 0);

        evaluate.Should().NotThrow("the zero-weight corner must be skipped, not sampled");
        frame.ReadTranslations()[0].X.Should().BeApproximately(0.3f, 1e-5f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void MotionNodes_RejectReentrantEntryPoints(int probe)
    {
        var node = new GuardProbeMotionNode(probe);
        var frame = new AnimationFrame(1, null);
        var arena = new FrameArena(1, null, capacity: 2);

        Action evaluate = () => node.Evaluate(0.0f, frame, arena, OneBone(), EmptyParams(), 0);

        evaluate.Should().Throw<AnimationException>()
            .Where(e => e.Code == AnimationErrorCode.EvaluationReentrancy);
    }

    [Fact]
    public void Blend1D_ReleasesArenaFramesWhenAChildThrows()
    {
        var goodClip = new AnimationClip(new ClipId("good"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);
        var poisonClip = new AnimationClip(new ClipId("poison"), 1.0f, [
            Translation(99, [0.0f, 1.0f], new float[6]),
        ]);
        var node = new Blend1DMotionNode("speed", [
            (0.0f, new ClipMotionNode(goodClip)),
            (1.0f, new ClipMotionNode(poisonClip)),
        ]);
        var store = new ParameterStore(new KeyValuePair<string, ParameterType>[]
        {
            new("speed", ParameterType.Float),
        });
        store.SetFloat("speed", 0.5f);

        var arena = new FrameArena(1, null, capacity: 4);
        var frame = new AnimationFrame(1, null);
        AnimationFrame held = arena.Alloc();

        Action evaluate = () => node.Evaluate(0.0f, frame, arena, OneBone(), store, 0);
        evaluate.Should().Throw<IndexOutOfRangeException>();

        AnimationFrame first = arena.Alloc();
        arena.Free();

        evaluate.Should().Throw<IndexOutOfRangeException>();

        AnimationFrame second = arena.Alloc();
        second.Should().BeSameAs(first, "the frames borrowed by the failed evaluation must be returned");

        arena.Free();
        arena.Free();
        held.Should().NotBeSameAs(first);
    }

    [Fact]
    public void StateMachine_NonFiniteDeltaTimeDoesNotPoisonTheClock()
    {
        var clip = new AnimationClip(new ClipId("idle"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);
        AnimationState[] states = [new(new StateId("idle"), new ClipMotionNode(clip))];
        var machine = new StateMachineInstance(states, [], 0);
        ParameterStore store = EmptyParams();
        var events = new List<ClipEvent>();

        machine.Update(float.NaN, store, events, 1.0f);
        float.IsFinite(machine.StateNormalizedTime).Should().BeTrue();
        machine.StateNormalizedTime.Should().Be(0.0f);

        machine.Update(float.PositiveInfinity, store, events, 1.0f);
        machine.StateNormalizedTime.Should().Be(0.0f);

        machine.Update(0.5f, store, events, 1.0f);
        machine.StateNormalizedTime.Should().BeGreaterThan(0.0f);

        Action badDuration = () => machine.CrossFade(0, float.NaN);
        badDuration.Should().Throw<ValidationException>();
        Action badOffset = () => machine.CrossFade(0, 0.1f, float.NaN);
        badOffset.Should().Throw<ValidationException>();
    }

    [Fact]
    public void Clip_SampleFailsBeforeWritingWhenACurveTargetIsMissing()
    {
        var morph = new CurveId("morph");
        var clip = new AnimationClip(new ClipId("with-curve"), 1.0f, [
            Translation(0, [0.0f, 1.0f], [5.0f, 0.0f, 0.0f, 5.0f, 0.0f, 0.0f]),
            new AnimationChannel(-1, ChannelTarget.Curve, InterpolationMode.Linear, [0.0f, 1.0f], [3.0f, 3.0f], morph),
        ]);
        var frame = new AnimationFrame(1, CurveLayout.Empty);

        Action sample = () => clip.Sample(0.5f, frame);

        sample.Should().Throw<AnimationException>()
            .Where(e => e.Code == AnimationErrorCode.ResolutionCurveNotFound);
        frame.ReadTranslations()[0].X.Should().Be(0.0f, "no channel may be written when prevalidation fails");
    }

    [Fact]
    public void Clip_RebuildChannelsRejectsDuplicateTracksAndKeepsTheOldSet()
    {
        var clip = new AnimationClip(new ClipId("stream"), 1.0f, [
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);

        Action rebuild = () => clip.RebuildChannels([
            Translation(0, [0.0f, 1.0f], new float[6]),
            Translation(0, [0.0f, 1.0f], new float[6]),
        ]);

        rebuild.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationClipDuplicateTrack);
        clip.Channels.Length.Should().Be(1, "a rejected rebuild must not publish a partial snapshot");
        clip.ChannelRevision.Should().Be(0);
    }

    [Fact]
    public void ClipMotionNode_RootDeltaFollowsRebuiltChannels()
    {
        var clip = new AnimationClip(new ClipId("root"), 1.0f, [
            Translation(1, [0.0f, 1.0f], new float[6]),
            Translation(0, [0.0f, 1.0f], [0.0f, 0.0f, 0.0f, 10.0f, 0.0f, 0.0f]),
        ]);
        var node = new ClipMotionNode(clip);
        Rig rig = TwoBone();

        node.ComputeRootDelta(0.25f, 0.75f, rig, out Vec3 deltaPos, out _);
        deltaPos.X.Should().BeApproximately(5.0f, 1e-5f);

        clip.RebuildChannels([
            Translation(1, [0.0f, 1.0f], new float[6]),
            Translation(0, [0.0f, 1.0f], [0.0f, 0.0f, 0.0f, 4.0f, 0.0f, 0.0f]),
        ]);

        node.ComputeRootDelta(0.25f, 0.75f, rig, out Vec3 rebuiltPos, out _);
        rebuiltPos.X.Should().BeApproximately(2.0f, 1e-5f, "the cached root channel index must follow the clip revision");
    }

    [Fact]
    public void ControllerBatchUpdate_MatchesSequentialUpdates()
    {
        AnimationController MakeController(int index, float slideTo)
        {
            var clip = new AnimationClip(new ClipId($"slide-{index}"), 1.0f, [
                Translation(1, [0.0f, 1.0f], [0.0f, 0.0f, 0.0f, slideTo, 0.0f, 0.0f]),
            ]);
            var idle = new AnimationState(new StateId("idle"), new ClipMotionNode(clip));
            var machine = new StateMachineInstance([idle], [], 0);
            var controller = new AnimationController(TwoBone(), EmptyParams(), null);
            controller.AddLayer(new AnimationLayer(new LayerId("base"), machine));
            return controller;
        }

        var controllers = new AnimationController[] { MakeController(0, 2.0f), MakeController(1, 4.0f), MakeController(2, 6.0f) };
        try
        {
            IList<ICollection<ClipEvent>> eventLists = [new List<ClipEvent>(), new List<ClipEvent>(), new List<ClipEvent>()];
            Vec3[] rootDeltas = new Vec3[controllers.Length];
            Quat[] rootRotations = new Quat[controllers.Length];

            AnimationController.UpdateAll(controllers, 0.5f, eventLists, rootDeltas, rootRotations);

            for (int i = 0; i < controllers.Length; i++)
            {
                float expected = (i + 1);
                controllers[i].CurrentFrame.ReadTranslations()[1].X.Should().BeApproximately(expected, 1e-5f);
                rootDeltas[i].Should().Be(Vec3.Zero);
            }

            Action mismatch = () => AnimationController.UpdateAll(
                controllers, 0.5f, new List<ICollection<ClipEvent>> { eventLists[0], eventLists[1] }, rootDeltas, rootRotations);
            mismatch.Should().Throw<ValidationException>();
        }
        finally
        {
            foreach (AnimationController controller in controllers)
            {
                controller.Dispose();
            }
        }
    }

    [Fact]
    public void PoseLanes_AliasFrameAndSoaStorageWithoutCopying()
    {
        var frame = new AnimationFrame(2, null);
        PoseLanes lanes = frame.GetLanes();
        lanes.BoneCount.Should().Be(2);
        lanes.Translations[1] = new Vec3(7.0f, 8.0f, 9.0f);
        frame.ReadTranslations()[1].Should().Be(new Vec3(7.0f, 8.0f, 9.0f));

        ReadOnlyPoseLanes readOnly = lanes.AsReadOnly();
        readOnly.Rotations.Length.Should().Be(2);
        readOnly.Curves.IsEmpty.Should().BeTrue();

        using var pose = new SoaPoseBuffer(2);
        PoseLanes soaLanes = PoseLanes.FromSoa(pose);
        soaLanes.BoneCount.Should().Be(2);
        soaLanes.Scales[0] = new Vec3(2.0f, 3.0f, 4.0f);
        pose.Scales[0].Should().Be(new Vec3(2.0f, 3.0f, 4.0f));
        soaLanes.Curves.IsEmpty.Should().BeTrue();

        Action invalid = () => _ = new PoseLanes(new float[3], new float[8], new float[6], default, boneCount: 2);
        invalid.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void LaneKernels_MatchFrameKernels()
    {
        Rig rig = TwoBone();

        static AnimationFrame Filled(int bones, float seed)
        {
            var frame = new AnimationFrame(bones, null);
            for (int i = 0; i < bones; i++)
            {
                frame.GetTranslations()[i] = new Vec3(seed + i, seed * 2.0f, -i);
                frame.GetRotations()[i] = Quat.Normalize(new Quat(0.1f * seed, 0.2f * i, -0.05f, 1.0f));
                frame.GetScales()[i] = new Vec3(1.0f + seed, 1.0f, 0.5f + i);
            }

            return frame;
        }

        AnimationFrame baseFrame = Filled(2, 1.0f);
        AnimationFrame overlayFrame = Filled(2, 3.0f);

        var expectedBlend = new AnimationFrame(2, null);
        BlendingKernels.BlendFrame(expectedBlend, baseFrame, overlayFrame, 0.3f);
        var actualBlend = new AnimationFrame(2, null);
        BlendingKernels.BlendFrame(actualBlend.GetLanes(), baseFrame.ReadLanes(), overlayFrame.ReadLanes(), 0.3f);
        actualBlend.ReadTranslations().ToArray().Should().Equal(expectedBlend.ReadTranslations().ToArray());
        actualBlend.ReadRotations().ToArray().Should().Equal(expectedBlend.ReadRotations().ToArray());
        actualBlend.ReadScales().ToArray().Should().Equal(expectedBlend.ReadScales().ToArray());

        var expectedAdditive = new AnimationFrame(2, null);
        BlendingKernels.ApplyAdditiveFrame(expectedAdditive, baseFrame, overlayFrame, rig, 0.5f);
        var actualAdditive = new AnimationFrame(2, null);
        BlendingKernels.ApplyAdditiveFrame(actualAdditive.GetLanes(), baseFrame.ReadLanes(), overlayFrame.ReadLanes(), rig, 0.5f);
        actualAdditive.ReadTranslations().ToArray().Should().Equal(expectedAdditive.ReadTranslations().ToArray());
        actualAdditive.ReadRotations().ToArray().Should().Equal(expectedAdditive.ReadRotations().ToArray());
        actualAdditive.ReadScales().ToArray().Should().Equal(expectedAdditive.ReadScales().ToArray());

        Vec3[] expectedT = new Vec3[2];
        Quat[] expectedR = new Quat[2];
        Vec3[] expectedS = new Vec3[2];
        Vec3[] actualT = new Vec3[2];
        Quat[] actualR = new Quat[2];
        Vec3[] actualS = new Vec3[2];
        BlendingKernels.ForwardKinematics(rig, baseFrame, expectedT, expectedR, expectedS);
        BlendingKernels.ForwardKinematics(rig, baseFrame.GetLanes(), actualT, actualR, actualS);
        actualT.Should().Equal(expectedT);
        actualR.Should().Equal(expectedR);
        actualS.Should().Equal(expectedS);
    }

    [Fact]
    public void SoaInterop_RoundTripsPoseLanesAndRejectsCountMismatch()
    {
        var layout = new CurveLayout(new Dictionary<CurveId, int> { [new CurveId("morph")] = 0 });
        var frame = new AnimationFrame(2, layout);
        frame.GetTranslations()[1] = new Vec3(5.0f, 6.0f, 7.0f);
        frame.GetRotations()[0] = Quat.Normalize(new Quat(0.1f, 0.2f, 0.3f, 1.0f));
        frame.GetScales()[0] = new Vec3(2.0f, 2.0f, 2.0f);
        frame.Curves.Write(new CurveId("morph"), 0.75f);

        using var pose = new SoaPoseBuffer(2);
        frame.CopyToSoa(pose);
        pose.Translations[1].Should().Be(new Vec3(5.0f, 6.0f, 7.0f));
        pose.Rotations[0].W.Should().BeApproximately(frame.ReadRotations()[0].W, 1e-6f);

        var restored = new AnimationFrame(2, layout);
        restored.Curves.Write(new CurveId("morph"), 0.25f);
        restored.CopyFromSoa(pose);
        restored.ReadTranslations().ToArray().Should().Equal(frame.ReadTranslations().ToArray());
        restored.ReadRotations().ToArray().Should().Equal(frame.ReadRotations().ToArray());
        restored.ReadScales().ToArray().Should().Equal(frame.ReadScales().ToArray());
        restored.Curves.Read(new CurveId("morph")).Should().Be(0.25f, "SoA has no curves; the frame's channels stay untouched");

        using var wrongSize = new SoaPoseBuffer(3);
        Action copyIn = () => frame.CopyToSoa(wrongSize);
        copyIn.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationClipMismatch);
        Action copyOut = () => restored.CopyFromSoa(wrongSize);
        copyOut.Should().Throw<ValidationException>()
            .Where(e => e.Code == AnimationErrorCode.ValidationClipMismatch);
    }

    private sealed class GuardProbeMotionNode(int probe) : MotionNode(MotionKind.Clip)
    {
        public override float GetDuration()
        {
            using EvaluationGuard guard = EnterEvaluation();
            return 0.0f;
        }

        public override void Bind(in MotionBindingContext context)
        {
            using EvaluationGuard guard = EnterEvaluation();
        }

        public override void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, out Vec3 deltaPos, out Quat deltaRot)
        {
            using EvaluationGuard guard = EnterEvaluation();
            deltaPos = Vec3.Zero;
            deltaRot = Quat.Identity;
        }

        public override void CollectEvents<TSink>(float prevNormTime, float curNormTime, float layerWeight, ref TSink sink)
        {
            using EvaluationGuard guard = EnterEvaluation();
        }

        public override void CollectEvents(float prevNormTime, float curNormTime, float layerWeight, ICollection<ClipEvent> outEvents)
        {
            using EvaluationGuard guard = EnterEvaluation();
        }

        public override void Evaluate(float normalizedTime, AnimationFrame outFrame, FrameArena arena, Rig rig, ParameterStore parameters, int depth)
        {
            using EvaluationGuard guard = EnterEvaluation();
            switch (probe)
            {
                case 0:
                    Bind(new MotionBindingContext(null, null, null));
                    break;
                case 1:
                    _ = GetDuration();
                    break;
                case 2:
                    CollectEvents(0.0f, 0.0f, 1.0f, new List<ClipEvent>());
                    break;
                default:
                    ComputeRootDelta(0.0f, 0.0f, rig, out _, out _);
                    break;
            }
        }
    }

    private sealed class ReentrantMotionNode : MotionNode
    {
        public ReentrantMotionNode() : base(MotionKind.Clip)
        {
        }

        public override float GetDuration() => 0.0f;

        public override void Bind(in MotionBindingContext context)
        {
        }

        public override void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, out Vec3 deltaPos, out Quat deltaRot)
        {
            deltaPos = Vec3.Zero;
            deltaRot = Quat.Identity;
        }

        public override void CollectEvents<TSink>(float prevNormTime, float curNormTime, float layerWeight, ref TSink sink)
        {
        }

        public override void CollectEvents(float prevNormTime, float curNormTime, float layerWeight, ICollection<ClipEvent> outEvents)
        {
        }

        public override void Evaluate(float normalizedTime, AnimationFrame outFrame, FrameArena arena, Rig rig, ParameterStore parameters, int depth)
        {
            using EvaluationGuard guard = EnterEvaluation();
            Evaluate(normalizedTime, outFrame, arena, rig, parameters, depth + 1);
        }
    }
}
