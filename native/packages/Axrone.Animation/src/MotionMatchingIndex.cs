namespace Axrone.Animation;

/// <summary>
/// Static KD-tree over candidate trajectory positions with exact best-first
/// search. Pruning uses a lower bound on the full match cost (trajectory
/// distance plus the minimum bias in the subtree), so the result is identical
/// to <see cref="MotionMatching.Search"/> while visiting far fewer candidates
/// on large databases. Ties keep the lowest candidate index, matching the
/// linear scan.
/// </summary>
public sealed class MotionMatchingIndex
{
    private const int LeafSize = 8;

    // Facing score is 0 in the ideal case; float rounding of the normalized dot
    // product can make it a hair negative, so the bound carries a small slack.
    private const float BoundSlack = 1e-4f;

    private readonly MotionMatchCandidate[] _candidates;
    private readonly int[] _indices;
    private readonly Node[] _nodes;

    /// <summary>Builds an index over a candidate set (copied; the source may be reused).</summary>
    public MotionMatchingIndex(ReadOnlySpan<MotionMatchCandidate> candidates)
    {
        _candidates = candidates.ToArray();
        _indices = new int[_candidates.Length];
        for (int i = 0; i < _indices.Length; i++)
        {
            _indices[i] = i;
        }

        if (_candidates.Length == 0)
        {
            _nodes = [];
            return;
        }

        var nodes = new List<Node>(Math.Max(1, (_candidates.Length * 2) / LeafSize));
        Build(nodes, 0, _candidates.Length);
        _nodes = [.. nodes];
    }

    /// <summary>Number of indexed candidates.</summary>
    public int CandidateCount => _indices.Length;

    /// <summary>Finds the best candidate exactly like <see cref="MotionMatching.Search"/>.</summary>
    public int Search(in MotionMatchQuery query, out float bestScore)
    {
        bestScore = float.MaxValue;
        if (_nodes.Length == 0)
        {
            return -1;
        }

        int bestIndex = -1;
        SearchNode(0, in query, ref bestScore, ref bestIndex);
        return bestIndex;
    }

    /// <summary>
    /// Collects the best <paramref name="indices"/>.Length candidates in
    /// ascending (score, index) order — identical to
    /// <see cref="MotionMatching.SearchK"/> — without allocating.
    /// </summary>
    public int SearchK(in MotionMatchQuery query, Span<int> indices, Span<float> scores)
    {
        int capacity = Math.Min(indices.Length, scores.Length);
        if (capacity == 0 || _nodes.Length == 0)
        {
            return 0;
        }

        Span<int> keptIndices = indices[..capacity];
        Span<float> keptScores = scores[..capacity];
        int count = 0;
        SearchNodeK(0, in query, keptIndices, keptScores, ref count);
        return count;
    }

    private void SearchNodeK(int nodeIndex, in MotionMatchQuery query, Span<int> indices, Span<float> scores, ref int count)
    {
        Node node = _nodes[nodeIndex];
        if (count == scores.Length && LowerBound(in query, in node) > scores[count - 1])
        {
            return;
        }

        if (node.Axis < 0)
        {
            for (int k = node.Start; k < node.Start + node.Count; k++)
            {
                int candidateIndex = _indices[k];
                if (!MotionMatching.TryScore(in query, in _candidates[candidateIndex], out float score))
                {
                    continue;
                }

                InsertCandidate(candidateIndex, score, indices, scores, ref count);
            }

            return;
        }

        Node left = _nodes[node.Left];
        Node right = _nodes[node.Right];
        float leftDistance = MinTrajectoryDistanceSq(query.TrajectoryPos, in left);
        float rightDistance = MinTrajectoryDistanceSq(query.TrajectoryPos, in right);

        if (leftDistance <= rightDistance)
        {
            SearchNodeK(node.Left, in query, indices, scores, ref count);
            SearchNodeK(node.Right, in query, indices, scores, ref count);
        }
        else
        {
            SearchNodeK(node.Right, in query, indices, scores, ref count);
            SearchNodeK(node.Left, in query, indices, scores, ref count);
        }
    }

    private static void InsertCandidate(int candidateIndex, float score, Span<int> indices, Span<float> scores, ref int count)
    {
        int capacity = scores.Length;
        int insert = count;
        while (insert > 0 && IsBefore(candidateIndex, score, indices[insert - 1], scores[insert - 1]))
        {
            insert--;
        }

        if (insert >= capacity)
        {
            return;
        }

        int last = Math.Min(count, capacity - 1);
        for (int move = last; move > insert; move--)
        {
            scores[move] = scores[move - 1];
            indices[move] = indices[move - 1];
        }

        scores[insert] = score;
        indices[insert] = candidateIndex;
        if (count < capacity)
        {
            count++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsBefore(int candidateIndex, float score, int otherIndex, float otherScore) =>
        score < otherScore || (score == otherScore && candidateIndex < otherIndex);

    private void SearchNode(int nodeIndex, in MotionMatchQuery query, ref float bestScore, ref int bestIndex)
    {
        Node node = _nodes[nodeIndex];
        if (bestIndex >= 0 && LowerBound(in query, in node) > bestScore)
        {
            return;
        }

        if (node.Axis < 0)
        {
            for (int k = node.Start; k < node.Start + node.Count; k++)
            {
                int candidateIndex = _indices[k];
                if (!MotionMatching.TryScore(in query, in _candidates[candidateIndex], out float score))
                {
                    continue;
                }

                if (score < bestScore || (score == bestScore && candidateIndex < bestIndex))
                {
                    bestScore = score;
                    bestIndex = candidateIndex;
                }
            }

            return;
        }

        Node left = _nodes[node.Left];
        Node right = _nodes[node.Right];
        float leftDistance = MinTrajectoryDistanceSq(query.TrajectoryPos, in left);
        float rightDistance = MinTrajectoryDistanceSq(query.TrajectoryPos, in right);

        // Nearer box first: the better bestScore arrives earlier and prunes more.
        if (leftDistance <= rightDistance)
        {
            SearchNode(node.Left, in query, ref bestScore, ref bestIndex);
            SearchNode(node.Right, in query, ref bestScore, ref bestIndex);
        }
        else
        {
            SearchNode(node.Right, in query, ref bestScore, ref bestIndex);
            SearchNode(node.Left, in query, ref bestScore, ref bestIndex);
        }
    }

    private static float LowerBound(in MotionMatchQuery query, in Node node)
    {
        // facingScore >= 0; continuity only lowers a matching candidate, so the
        // largest possible reward is subtracted for every subtree.
        float bias = node.MinBias - MathF.Max(0.0f, query.ContinuityBias);
        return bias + MinTrajectoryDistanceSq(query.TrajectoryPos, in node) - BoundSlack;
    }

    private static float MinTrajectoryDistanceSq(Vec3 point, in Node node)
    {
        float dx = point.X < node.Min.X ? node.Min.X - point.X : (point.X > node.Max.X ? point.X - node.Max.X : 0.0f);
        float dy = point.Y < node.Min.Y ? node.Min.Y - point.Y : (point.Y > node.Max.Y ? point.Y - node.Max.Y : 0.0f);
        float dz = point.Z < node.Min.Z ? node.Min.Z - point.Z : (point.Z > node.Max.Z ? point.Z - node.Max.Z : 0.0f);
        return (dx * dx) + (dy * dy) + (dz * dz);
    }

    private int Build(List<Node> nodes, int start, int count)
    {
        Vec3 min = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vec3 max = new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        float minBias = float.PositiveInfinity;
        for (int i = start; i < start + count; i++)
        {
            MotionMatchCandidate candidate = _candidates[_indices[i]];
            Vec3 position = candidate.TrajectoryPos;
            min = new Vec3(MathF.Min(min.X, position.X), MathF.Min(min.Y, position.Y), MathF.Min(min.Z, position.Z));
            max = new Vec3(MathF.Max(max.X, position.X), MathF.Max(max.Y, position.Y), MathF.Max(max.Z, position.Z));
            minBias = MathF.Min(minBias, candidate.CostBias);
        }

        if (count <= LeafSize)
        {
            nodes.Add(new Node(start, count, -1, -1, -1, min, max, minBias));
            return nodes.Count - 1;
        }

        Vec3 extent = max - min;
        int axis = extent.X >= extent.Y && extent.X >= extent.Z
            ? 0
            : extent.Y >= extent.Z
                ? 1
                : 2;

        _indices.AsSpan(start, count).Sort(new AxisComparer(_candidates, axis));

        int mid = start + (count / 2);
        int nodeIndex = nodes.Count;
        nodes.Add(default);
        int left = Build(nodes, start, mid - start);
        int right = Build(nodes, mid, start + count - mid);
        nodes[nodeIndex] = new Node(start, count, axis, left, right, min, max, minBias);
        return nodeIndex;
    }

    private readonly struct AxisComparer(MotionMatchCandidate[] candidates, int axis) : IComparer<int>
    {
        public int Compare(int a, int b)
        {
            float va = Axis(candidates[a].TrajectoryPos);
            float vb = Axis(candidates[b].TrajectoryPos);
            int byValue = va.CompareTo(vb);
            return byValue != 0 ? byValue : a.CompareTo(b);
        }

        private float Axis(Vec3 point) => axis switch
        {
            0 => point.X,
            1 => point.Y,
            _ => point.Z,
        };
    }

    private readonly struct Node(
        int start,
        int count,
        int axis,
        int left,
        int right,
        Vec3 min,
        Vec3 max,
        float minBias)
    {
        public readonly int Start = start;
        public readonly int Count = count;
        public readonly int Axis = axis;
        public readonly int Left = left;
        public readonly int Right = right;
        public readonly Vec3 Min = min;
        public readonly Vec3 Max = max;
        public readonly float MinBias = minBias;
    }
}
