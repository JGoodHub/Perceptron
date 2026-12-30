using NeuralNet;
using Unity.Profiling;

public class AgentEntity<TAgentBody> where TAgentBody : IAgentBody
{
    private MultiLayerPerceptron _perceptron;
    private TAgentBody _agentBody;
    private float _fitness;

    private static readonly ProfilerMarker SenseMarker = new ProfilerMarker("Agent.Sense");
    private static readonly ProfilerMarker ThinkMarker = new ProfilerMarker("Agent.Think");
    private static readonly ProfilerMarker ActMarker = new ProfilerMarker("Agent.Act");

    public MultiLayerPerceptron Perceptron => _perceptron;

    public TAgentBody AgentBody => _agentBody;

    public float Fitness => _agentBody.GetFitness();

    public AgentEntity(MultiLayerPerceptron perceptron)
    {
        _perceptron = perceptron;
    }

    public void AssignBrain(MultiLayerPerceptron perceptron)
    {
        _perceptron = perceptron;
    }

    public void AssignBody(TAgentBody agentBody)
    {
        _agentBody = agentBody;
    }

    public void UpdateBrain()
    {
        SenseMarker.Begin();
        float[] inputActivations = _agentBody.GetInputActivations();
        SenseMarker.End();

        ThinkMarker.Begin();
        float[] outputActivations = _perceptron.Process(inputActivations);
        ThinkMarker.End();

        ActMarker.Begin();
        _agentBody.ActionOutputs(outputActivations);
        ActMarker.End();
    }
}