using UnityEngine;

public interface ITrainingEnvironment
{
    /// <summary>Where agents are placed at the start of each generation.</summary>
    public Transform StartTransform { get; }
}
