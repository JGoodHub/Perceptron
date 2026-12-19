using UnityEngine;

public class DroneTrainingEnvironment : MonoBehaviour, ITrainingEnvironment
{
    [SerializeField] private Transform _startingPoint;

    public Transform StartTransform => _startingPoint != null ? _startingPoint : transform;
}
