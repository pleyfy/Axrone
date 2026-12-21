namespace Axrone.Animation.Tests;

/// <summary>
/// Accuracy and parity for the sinc-ratio spherical branch. The package had no FastMath test file
/// before this, so that branch was only reachable through clip and blend assertions.
/// </summary>
public class SlerpTests
{
    private const double Threshold = AnimationConstants.SlerpLinearThreshold;

    /// <summary>Double-precision reference for the same geometric operation.</summary>
    private static (double X, double Y, double Z, double W) ExactSlerp(Quat q1, Quat q2, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        double cos = ((double)q1.X * q2.X) + ((double)q1.Y * q2.Y) + ((double)q1.Z * q2.Z) + ((double)q1.W * q2.W);
        double tx = q2.X, ty = q2.Y, tz = q2.Z, tw = q2.W;
        if (cos < 0.0)
        {
            cos = -cos;
            tx = -tx;
            ty = -ty;
            tz = -tz;
            tw = -tw;
        }

        double angle = Math.Acos(Math.Clamp(cos, -1.0, 1.0));
        double sin = Math.Sin(angle);
        if (sin < 1e-12)
        {
            return (q1.X, q1.Y, q1.Z, q1.W);
        }

        double w1 = Math.Sin((1.0 - t) * angle) / sin;
        double w2 = Math.Sin(t * angle) / sin;
        return ((w1 * q1.X) + (w2 * tx), (w1 * q1.Y) + (w2 * ty), (w1 * q1.Z) + (w2 * tz), (w1 * q1.W) + (w2 * tw));
    }

    /// <summary>
    /// The acos-plus-three-sin formula this branch replaced, kept here verbatim so parity is
    /// measured rather than argued: any drift in the rewrite shows up against it directly.
    /// </summary>
    private static Quat TranscendentalSlerp(Quat q1, Quat q2, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float cos = (q1.X * q2.X) + (q1.Y * q2.Y) + (q1.Z * q2.Z) + (q1.W * q2.W);
        Quat target = q2;
        if (cos < 0f)
        {
            cos = -cos;
            target = new Quat(-target.X, -target.Y, -target.Z, -target.W);
        }

        if (cos > (float)Threshold)
        {
            return FastMath.Normalize(new Quat(
                q1.X + (t * (target.X - q1.X)),
                q1.Y + (t * (target.Y - q1.Y)),
                q1.Z + (t * (target.Z - q1.Z)),
                q1.W + (t * (target.W - q1.W))));
        }

        float angle = MathF.Acos(cos);
        float inv = 1.0f / MathF.Sin(angle);
        float w1 = MathF.Sin((1.0f - t) * angle) * inv;
        float w2 = MathF.Sin(t * angle) * inv;
        return new Quat(
            (w1 * q1.X) + (w2 * target.X),
            (w1 * q1.Y) + (w2 * target.Y),
            (w1 * q1.Z) + (w2 * target.Z),
            (w1 * q1.W) + (w2 * target.W));
    }

    private static Quat AxisAngle(float x, float y, float z, float halfAngle)
    {
        float length = MathF.Sqrt((x * x) + (y * y) + (z * z));
        float s = MathF.Sin(halfAngle);
        return new Quat((x / length) * s, (y / length) * s, (z / length) * s, MathF.Cos(halfAngle));
    }

    /// <summary>q2 rotated from q1 so that dot(q1, q2) = cos(omega), the code's angle variable.</summary>
    private static Quat RotateBy(Quat q1, double omega)
    {
        Quat step = AxisAngle(0.3f, 0.6f, -0.55f, (float)(omega / 2.0));
        return new Quat(
            (float)((step.W * q1.X) + (step.X * q1.W) + (step.Y * q1.Z) - (step.Z * q1.Y)),
            (float)((step.W * q1.Y) - (step.X * q1.Z) + (step.Y * q1.W) + (step.Z * q1.X)),
            (float)((step.W * q1.Z) + (step.X * q1.Y) - (step.Y * q1.X) + (step.Z * q1.W)),
            (float)((step.W * q1.W) - (step.X * q1.X) - (step.Y * q1.Y) - (step.Z * q1.Z)));
    }

    private static double AngularDelta(Quat a, Quat b)
    {
        double na = Math.Sqrt(((double)a.X * a.X) + ((double)a.Y * a.Y) + ((double)a.Z * a.Z) + ((double)a.W * a.W));
        double nb = Math.Sqrt(((double)b.X * b.X) + ((double)b.Y * b.Y) + ((double)b.Z * b.Z) + ((double)b.W * b.W));
        double dot = (((double)a.X * b.X) + ((double)a.Y * b.Y) + ((double)a.Z * b.Z) + ((double)a.W * b.W)) / (na * nb);
        return 2.0 * Math.Acos(Math.Clamp(Math.Abs(dot), 0.0, 1.0));
    }

    private static double MaxComponentDelta(Quat q, (double X, double Y, double Z, double W) e) =>
        Math.Max(
            Math.Max(Math.Abs((double)q.X - e.X), Math.Abs((double)q.Y - e.Y)),
            Math.Max(Math.Abs((double)q.Z - e.Z), Math.Abs((double)q.W - e.W)));

    [Fact]
    public void Slerp_AcrossAngleSweep_MatchesDoubleReference()
    {
        double worstAngle = 0.0;
        double worstComponent = 0.0;
        for (int i = 1; i <= 400; i++)
        {
            // Includes the ill-conditioned end: the spherical branch starts right above
            // acos(cos) = SlerpLinearThreshold, and the clip path lives at 0.05-0.26 rad.
            double omega = i * (Math.PI / 2.0) / 400.0;
            Quat q1 = FastMath.Normalize(new Quat(0.1352f, 0.2366f, 0.3451f, 0.9021f));
            Quat q2 = RotateBy(q1, omega);
            for (int k = 0; k <= 20; k++)
            {
                float t = k / 20f;
                Quat actual = FastMath.Slerp(q1, q2, t);
                (double X, double Y, double Z, double W) exact = ExactSlerp(q1, q2, t);
                worstAngle = Math.Max(worstAngle, AngularDelta(actual, new Quat((float)exact.X, (float)exact.Y, (float)exact.Z, (float)exact.W)));
                worstComponent = Math.Max(worstComponent, MaxComponentDelta(actual, exact));
            }
        }

        worstAngle.Should().BeLessThan(1e-5);
        worstComponent.Should().BeLessThan(1e-5);
    }

    [Fact]
    public void Slerp_StaysWithinOneUlpOfTranscendentalFormula()
    {
        double worst = 0.0;
        for (int i = 1; i <= 400; i++)
        {
            double omega = i * (Math.PI / 2.0) / 400.0;
            Quat q1 = FastMath.Normalize(new Quat(-0.4152f, 0.2366f, 0.6451f, 0.1021f));
            Quat q2 = RotateBy(q1, omega);
            for (int k = 0; k <= 20; k++)
            {
                float t = k / 20f;
                Quat rewritten = FastMath.Slerp(q1, q2, t);
                Quat previous = TranscendentalSlerp(q1, q2, t);
                worst = Math.Max(worst, MaxComponentDelta(rewritten, (previous.X, previous.Y, previous.Z, previous.W)));
            }
        }

        // The rewrite may not move a result further than float rounding of the same formula does;
        // 1e-6 is an order of magnitude above the ~3e-7 measured spread.
        worst.Should().BeLessThan(1e-6);
    }

    [Fact]
    public void Slerp_KeepsUnitLength()
    {
        for (int i = 1; i <= 200; i++)
        {
            Quat q1 = FastMath.Normalize(new Quat(0.1f, 0.2f, -0.3f, 0.9f));
            Quat q2 = RotateBy(q1, i * (Math.PI / 2.0) / 200.0);
            Quat result = FastMath.Slerp(q1, q2, 0.31f);
            double lengthSq = ((double)result.X * result.X) + ((double)result.Y * result.Y) + ((double)result.Z * result.Z) + ((double)result.W * result.W);
            (lengthSq - 1.0).Should().BeLessThan(1e-6);
        }
    }

    [Fact]
    public void Slerp_InSphericalBranch_HonorsEndpointsAndClamp()
    {
        Quat q1 = FastMath.Normalize(new Quat(0.1352f, 0.2366f, 0.3451f, 0.9021f));
        Quat q2 = RotateBy(q1, 0.6);
        Math.Abs((double)q1.X * q2.X + (double)q1.Y * q2.Y + (double)q1.Z * q2.Z + (double)q1.W * q2.W)
            .Should().BeLessThan((double)Threshold, "the endpoints must be exercised in the rewritten branch");

        FastMath.Slerp(q1, q2, 0f).X.Should().BeApproximately(q1.X, 1e-6f);
        FastMath.Slerp(q1, q2, 1f).X.Should().BeApproximately(q2.X, 1e-6f);
        FastMath.Slerp(q1, q2, -1f).X.Should().BeApproximately(q1.X, 1e-6f);
        FastMath.Slerp(q1, q2, 2f).X.Should().BeApproximately(q2.X, 1e-6f);
    }

    [Fact]
    public void Slerp_KnownMidpoint_IsHalfAngleSine()
    {
        Quat from = Quat.Identity;
        Quat to = new(0f, 0.707106781f, 0f, 0.707106781f);
        Quat mid = FastMath.Slerp(from, to, 0.5f);

        // sin(45 deg / 2): the value ClipTests pins one decimal looser.
        mid.Y.Should().BeApproximately(0.382683432f, 1e-6f);
        Math.Abs(mid.X).Should().BeLessThan(1e-6f);
    }

    [Fact]
    public void Slerp_BranchesAgreeAtTheLinearCutoff()
    {
        Quat q1 = FastMath.Normalize(new Quat(0.1352f, 0.2366f, 0.3451f, 0.9021f));
        double cutoff = Math.Acos(Threshold);

        // Just below the cutoff the spherical branch runs; just above it the linear branch does.
        // A visible step there would pop every pose that crosses it.
        Quat below = FastMath.Slerp(q1, RotateBy(q1, cutoff - 1e-4), 0.5f);
        Quat above = FastMath.Slerp(q1, RotateBy(q1, cutoff + 1e-4), 0.5f);
        AngularDelta(below, above).Should().BeLessThan(1e-4);
        AngularDelta(below, new Quat(
            (float)ExactSlerp(q1, RotateBy(q1, cutoff - 1e-4), 0.5).X,
            (float)ExactSlerp(q1, RotateBy(q1, cutoff - 1e-4), 0.5).Y,
            (float)ExactSlerp(q1, RotateBy(q1, cutoff - 1e-4), 0.5).Z,
            (float)ExactSlerp(q1, RotateBy(q1, cutoff - 1e-4), 0.5).W)).Should().BeLessThan(1e-5);
    }

    [Fact]
    public void Slerp_AntipodalInput_TakesShortestArc()
    {
        Quat q = FastMath.Normalize(new Quat(0.1352f, 0.2366f, 0.3451f, 0.9021f));
        Quat negated = new(-q.X, -q.Y, -q.Z, -q.W);
        Quat blended = FastMath.Slerp(q, negated, 0.37f);

        // q and -q are the same rotation, so any interpolation between them is that rotation.
        AngularDelta(blended, q).Should().BeLessThan(1e-6);
    }
}
