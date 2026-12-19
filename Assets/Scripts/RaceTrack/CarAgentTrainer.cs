using UnityEngine;

public class CarAgentTrainer : AgentTrainer<CarAgentTrainer, CarAgent>
{
    [SerializeField]
    private GameObject _carAgentPrefab;

    protected override ITrainingEnvironment GetTrainingEnvironment() => TrackManager.Singleton.CurrentTrack;

    protected override ITrainingEnvironment GetNextTrainingEnvironment()
    {
        TrackManager.Singleton.IncrementTrack();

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
        foreach (AgentEntity<CarAgent> agentEntity in AgentsPool.AgentEntities)
        {
            agentEntity.AgentBody.SetBestAgent(agentEntity.AgentBody == CurrentBestAgent);
        }
    }

    protected override void OnAgentCompleted(CarAgent agentBody)
    {
        agentBody.HandleAgentCompleted();
    }

    protected override void SetAgentVisible(CarAgent agentBody, bool visible)
    {
        agentBody.Graphics.SetVisible(visible);
    }
}
