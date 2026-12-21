namespace Axrone.Animation;

/// <summary>Temporal curve applied to transition progress.</summary>
public enum TransitionEasing
{
    /// <summary>Constant-rate blend.</summary>
    Linear = 0,

    /// <summary>Smooth acceleration and deceleration.</summary>
    SmoothStep = 1,

    /// <summary>Accelerating blend.</summary>
    EaseIn = 2,

    /// <summary>Decelerating blend.</summary>
    EaseOut = 3,

    /// <summary>Accelerate then decelerate.</summary>
    EaseInOut = 4,
}

/// <summary>Temporal curve evaluation for transition progress.</summary>
public static class TransitionEasingExtensions
{
    /// <summary>Applies the easing curve to a clamped progress value.</summary>
    public static float Evaluate(this TransitionEasing easing, float progress)
    {
        float t = FastMath.Clamp01(progress);
        return easing switch
        {
            TransitionEasing.SmoothStep => t * t * (3.0f - (2.0f * t)),
            TransitionEasing.EaseIn => t * t,
            TransitionEasing.EaseOut => 1.0f - ((1.0f - t) * (1.0f - t)),
            TransitionEasing.EaseInOut => t < 0.5f
                ? 2.0f * t * t
                : 1.0f - (0.5f * (2.0f - (2.0f * t)) * (2.0f - (2.0f * t))),
            _ => t,
        };
    }
}
