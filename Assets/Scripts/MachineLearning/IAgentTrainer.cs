using System;
using System.Collections.Generic;
using GoodHub.Core.Runtime.Observables;
using UnityEngine;

/// <summary>
/// Non-generic view of an <see cref="AgentTrainer{TAgentTrainer,TAgentBody}"/>, so UI like the graph window
/// can work with whichever trainer is in the scene.
/// </summary>
public interface IAgentTrainer
{
    event Action OnFitnessDataUpdated;

    bool YieldEveryFrame { get; set; }

    bool YieldEveryAgent { get; set; }

    ObservableBool OnlyShowBestAgents { get; }

    int GenerationIndex { get; }

    int StagnantGenerationCountdown { get; }

    List<Vector2> ActiveEnvironmentFitnessData { get; }
}
