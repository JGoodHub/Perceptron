using UnityEngine;

public class DroneAgentTrainer : AgentTrainer<DroneAgentTrainer, DroneAgent>
{
    [Tooltip("A drone prefab, or the drone already in the scene. A scene drone is hidden and used as the template.")]
    [SerializeField]
    private DroneAgent _droneAgentPrefab;
    [SerializeField]
    private DroneTrainingEnvironment _trainingEnvironment;

    protected override void OnStart()
    {
        // A template drone placed in the scene shouldn't take part in training itself
        if (_droneAgentPrefab.gameObject.scene.IsValid())
            _droneAgentPrefab.gameObject.SetActive(false);
    }

    protected override ITrainingEnvironment GetTrainingEnvironment() =>
        _trainingEnvironment != null ? _trainingEnvironment : null;

    protected override DroneAgent CreateAgentBody(AgentEntity<DroneAgent> agentEntity, int agentIndex)
    {
        DroneAgent droneAgent = Instantiate(_droneAgentPrefab, transform);
        droneAgent.gameObject.name = $"{_droneAgentPrefab.name}_{agentIndex}";
        droneAgent.gameObject.SetActive(true);

        return droneAgent;
    }
}
