using NeuralNet;
using UnityEngine;

public class DroneAgentTrainer : AgentTrainer<DroneAgentTrainer, DroneAgent>
{
    [Tooltip("A drone prefab, or the drone already in the scene. A scene drone is hidden and used as the template.")]
    [SerializeField]
    private DroneAgent _droneAgentPrefab;
    [SerializeField]
    private DroneTrainingEnvironment _trainingEnvironment;
    [Tooltip("When training stops improving, move on to a new random route, so the drones learn to fly any route rather than memorise one")]
    [SerializeField]
    private bool _newRouteWhenStagnant = true;
    [Tooltip("Once a drone has flown the whole route, drones still flying after this multiple of the best time are stopped: they can't beat it and only slow the generation down. 0 turns the limit off")]
    [SerializeField]
    private float _completionTimeLimitFactor = 1.3f;

    private readonly CourseTimeLimit _completionTimeLimit = new CourseTimeLimit();

    protected override void OnStart()
    {
        // A template drone placed in the scene shouldn't take part in training itself
        if (_droneAgentPrefab.gameObject.scene.IsValid())
            _droneAgentPrefab.gameObject.SetActive(false);

        LayerParams[] layers = _parameters.LayerParams;

        if (layers.Length < 2 || layers[0].NeuronCount != DroneAgent.InputCount || layers[^1].NeuronCount != DroneAgent.OutputCount)
        {
            Debug.LogError($"{name}: the network needs {DroneAgent.InputCount} neurons in its first layer and " +
                $"{DroneAgent.OutputCount} in its last to match the drone's inputs and outputs");
        }
    }

    protected override ITrainingEnvironment GetTrainingEnvironment() =>
        _trainingEnvironment != null ? _trainingEnvironment : null;

    protected override ITrainingEnvironment GetNextTrainingEnvironment()
    {
        if (_newRouteWhenStagnant)
            _trainingEnvironment.GenerateNextRoute();

        return _trainingEnvironment;
    }

    protected override DroneAgent CreateAgentBody(AgentEntity<DroneAgent> agentEntity, int agentIndex)
    {
        DroneAgent droneAgent = Instantiate(_droneAgentPrefab, transform);
        droneAgent.gameObject.name = $"{_droneAgentPrefab.name}_{agentIndex}";
        droneAgent.gameObject.SetActive(true);

        return droneAgent;
    }

    protected override void ResetAgent(DroneAgent agentBody, ITrainingEnvironment environment)
    {
        agentBody.SetEnvironment(_trainingEnvironment);

        base.ResetAgent(agentBody, environment);
    }

    protected override void OnGenerationStarted()
    {
        // A best time only counts on the route it was set on
        float timeLimit = _completionTimeLimit.GetTimeLimit(_trainingEnvironment.RouteVersion, _completionTimeLimitFactor);

        foreach (AgentEntity<DroneAgent> agentEntity in AgentsPool.AgentEntities)
        {
            agentEntity.AgentBody.SetTimeLimit(timeLimit);
            agentEntity.AgentBody.SetBestAgent(agentEntity.AgentBody == CurrentBestAgent);
        }
    }

    protected override void OnAgentCompleted(DroneAgent agentBody)
    {
        if (agentBody.State == DroneAgent.DroneState.Completed)
            _completionTimeLimit.RecordFinish(agentBody.TimeAlive);
    }
}
