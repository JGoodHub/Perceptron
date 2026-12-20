using UnityEngine;

/// <summary>
/// The best time anyone has finished the current course in, and the time limit it sets for the next generation:
/// agents still going after a multiple of the best time can't beat it, so stopping them only saves time.
/// </summary>
public class CourseTimeLimit
{
    private object _course;
    private float _bestTime = float.PositiveInfinity;

    /// <summary>The time limit for the next generation, or infinity while nobody has finished.</summary>
    /// <param name="course">Identifies the course. The best time is forgotten when it changes, since it was set on
    /// a different course.</param>
    /// <param name="factor">Multiple of the best time to allow; 0 or less turns the limit off.</param>
    public float GetTimeLimit(object course, float factor)
    {
        if (Equals(_course, course) == false)
        {
            _course = course;
            _bestTime = float.PositiveInfinity;
        }

        return factor > 0f ? _bestTime * factor : float.PositiveInfinity;
    }

    public void RecordFinish(float time)
    {
        _bestTime = Mathf.Min(_bestTime, time);
    }
}
