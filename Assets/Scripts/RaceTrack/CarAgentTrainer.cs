using UnityEngine;

public class CarAgentTrainer : AgentTrainer<CarAgentTrainer, CarAgent>
{
    [SerializeField]
    private GameObject _carAgentPrefab;
    [Tooltip("Once a car has finished on this track, cars still driving after this multiple of the best lap time are stopped: they can't beat it and only slow the generation down. 0 turns the limit off")]
    [SerializeField]
    private float _lapTimeLimitFactor = 1.3f;

    private readonly CourseTimeLimit _lapTimeLimit = new CourseTimeLimit();

    protected override ITrainingEnvironment GetTrainingEnvironment() => TrackManager.Singleton.CurrentTrack;

    protected override ITrainingEnvironment GetNextTrainingEnvironment()
    {
        TrackManager.Singleton.GenerateNextTrack();

        return TrackManager.Singleton.CurrentTrack;
    }

    protected override CarAgent CreateAgentBody(AgentEntity<CarAgent> agentEntity, int agentIndex)
    {
        CarAgent carAgent = Instantiate(_carAgentPrefab, transform).GetComponent<CarAgent>();
        carAgent.gameObject.name = $"{_carAgentPrefab.name}_{agentIndex}";

        carAgent.InitialiseGraphics(agentEntity.Perceptron.Seed, agentIndex);

        return carAgent;
    }

    protected override void OnGenerationStarted()
    {
        // A lap time only counts on the track it was set on; after a new track, this population hasn't driven it yet
        float timeLimit = _lapTimeLimit.GetTimeLimit(TrackManager.Singleton.CurrentTrack.Version, _lapTimeLimitFactor);

        foreach (AgentEntity<CarAgent> agentEntity in AgentsPool.AgentEntities)
        {
            agentEntity.AgentBody.SetBestAgent(agentEntity.AgentBody == CurrentBestAgent);
            agentEntity.AgentBody.SetTimeLimit(timeLimit);
        }
    }

    protected override void OnAgentCompleted(CarAgent agentBody)
    {
        agentBody.HandleAgentCompleted();

        if (agentBody.State == CarAgent.AgentState.Finished)
            _lapTimeLimit.RecordFinish(agentBody.TimeAlive);
    }

    protected override void SetAgentVisible(CarAgent agentBody, bool visible)
    {
        agentBody.Graphics.SetVisible(visible);
    }
}
