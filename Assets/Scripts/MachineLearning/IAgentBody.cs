public interface IAgentBody
{
    /// <summary>False once the agent has finished this generation (crashed, timed out, reached the goal, ...).</summary>
    public bool IsActive { get; }


    public float[] GetInputActivations();

    public void ActionOutputs(float[] outputs);

    public float GetFitness();

    public void ResetBody();

    public void UpdateWithTime(float deltaTime);
}