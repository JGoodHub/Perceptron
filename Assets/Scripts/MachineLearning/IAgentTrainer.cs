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

    /// <summary>How many agents run in each generation.</summary>
    int AgentCount { get; }

    /// <summary>How many of this generation's agents are still going: not crashed, stopped or finished.</summary>
    int ActiveAgentCount { get; }

    int StagnantGenerationCountdown { get; }

    List<Vector2> ActiveEnvironmentFitnessData { get; }

    /// <summary>Save the last finished generation, best first, to a JSON file in <see cref="PopulationFile.DefaultFolder"/>.</summary>
    /// <param name="message">What happened, to show the user.</param>
    bool SavePopulation(out string message);

    /// <summary>
    /// Read a saved population. From the next generation its agents replace the current ones, and its generation count
    /// and fitness history replace this run's.
    /// </summary>
    /// <param name="message">What happened, to show the user.</param>
    bool LoadPopulation(string path, out string message);
}
