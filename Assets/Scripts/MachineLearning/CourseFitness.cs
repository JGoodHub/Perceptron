using UnityEngine;

/// <summary>
/// Fitness for agents racing along a course to a finish, such as cars round a track or drones through a route.
/// Every agent that finishes outranks every agent that didn't; finishers rank by time, the rest by how far they got.
/// </summary>
public static class CourseFitness
{
    /// <summary>
    /// 200 plus 100 times the ideal time over the agent's time: about 200 to 300, higher for a quicker finish.
    /// </summary>
    /// <param name="idealTime">The time to cover the course at the reference speed, such as a car's top speed.</param>
    public static float Finished(float idealTime, float time)
    {
        return 200f + 100f * idealTime / Mathf.Max(time, 0.0001f);
    }

    /// <summary>
    /// 0 to 100 for the share of the course covered, plus up to <paramref name="paceBonus"/> for covering it at the
    /// reference speed. The bonus ranks the quicker of two agents that got about as far higher; keep it small or it
    /// rewards rushing into the first obstacle.
    /// </summary>
    /// <param name="progress">Share of the course covered, 0 to 1.</param>
    /// <param name="pace">Average speed over the part covered, as a fraction of the reference speed.</param>
    public static float Unfinished(float progress, float pace, float paceBonus)
    {
        return 100f * Mathf.Clamp01(progress) + paceBonus * Mathf.Clamp01(pace);
    }
}
