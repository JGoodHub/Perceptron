using UnityEngine;

public interface ITrainingEnvironment
{
    /// <summary>Where agents are placed at the start of each generation.</summary>
    public Transform StartTransform { get; }

    /// <summary>
    /// What the course is called in the fitness history, so each course gets its own. By default the object's
    /// name, such as TrackOne.
    /// </summary>
    public string CourseName => this is Object unityObject ? unityObject.name : GetType().Name;
}
