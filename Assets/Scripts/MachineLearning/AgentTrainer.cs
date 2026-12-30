using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using GoodHub.Core.Runtime;
using GoodHub.Core.Runtime.Observables;
using NeuralNet;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Serialization;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Shared genetic training loop. Subclasses supply the agent bodies and the environment they train in;
/// the base class runs the generations, tracks fitness and stagnation, culls and repopulates the pool,
/// and exports the best perceptron when training finishes.
/// </summary>
public abstract class AgentTrainer<TAgentTrainer, TAgentBody> : SceneSingleton<TAgentTrainer>, IAgentTrainer
    where TAgentTrainer : AgentTrainer<TAgentTrainer, TAgentBody>
    where TAgentBody : Component, IAgentBody
{
    [SerializeField]
    protected TrainingParameters _parameters;
    [SerializeField]
    private ScriptablePerceptron _outputPerceptron;
    [SerializeField]
    private int _maxGenerations = 9999;
    [SerializeField]
    private int _stagnantGenerationThreshold = 50;
    [Tooltip("A saved population (the inspector's Save button) to start from instead of random networks. " +
             "Training carries on from the generation after the saved one, with its fitness history")]
    [SerializeField]
    private TextAsset _startingPopulation;

    [Space]
    [SerializeField, FormerlySerializedAs("YieldEveryFrame")]
    private bool _yieldEveryFrame;
    [SerializeField, FormerlySerializedAs("YieldEveryAgent")]
    private bool _yieldEveryAgent;

    // Longest to simulate without drawing a frame, in seconds, so the camera and the inspector keep responding however
    // long the agents go between yields
    private const float MaxTimeBetweenFrames = 0.05f;

    private static readonly ProfilerMarker TickMarker = new ProfilerMarker("AgentTrainer.Tick");
    private static readonly ProfilerMarker MoveMarker = new ProfilerMarker("Agent.Move");
    private static readonly ProfilerMarker PhysicsMarker = new ProfilerMarker("AgentTrainer.SimulatePhysics");

    protected AgentsPool<TAgentBody> AgentsPool;

    private int _stagnantGenerationCountdown;

    private ITrainingEnvironment _activeTrainingEnvironment;

    // Best fitness per generation, per course (by name, so a saved history can be put back), for the graph
    private readonly Dictionary<string, List<Vector2>> _fitnessData = new Dictionary<string, List<Vector2>>();

    // Every finished generation in order, for saving with the population
    private readonly List<PopulationFile.GenerationRecord> _history = new List<PopulationFile.GenerationRecord>();

    private List<AgentEntity<TAgentBody>> _lastGenerationStandings = new List<AgentEntity<TAgentBody>>();

    // The last finished generation's networks and fitness, best first, for saving. Breeding never changes a network
    // in place (children are new networks), so these stay as they were when the generation finished.
    private List<PopulationFile.Entry> _lastGeneration = new List<PopulationFile.Entry>();
    private int _lastGenerationIndex;
    private PopulationFile.PopulationData _pendingPopulation;

    public event Action OnFitnessDataUpdated;

    public bool YieldEveryFrame
    {
        get => _yieldEveryFrame;
        set => _yieldEveryFrame = value;
    }

    public bool YieldEveryAgent
    {
        get => _yieldEveryAgent;
        set => _yieldEveryAgent = value;
    }

    public ObservableBool OnlyShowBestAgents { get; } = ObservableBool.False;

    public int GenerationIndex { get; private set; }

    public int AgentCount => AgentsPool != null ? AgentsPool.AgentEntities.Count : 0;

    public int ActiveAgentCount
    {
        get
        {
            if (AgentsPool == null)
                return 0;

            int count = 0;

            foreach (AgentEntity<TAgentBody> agentEntity in AgentsPool.AgentEntities)
            {
                if (agentEntity.AgentBody != null && agentEntity.AgentBody.IsActive)
                    count++;
            }

            return count;
        }
    }

    public int StagnantGenerationCountdown => _stagnantGenerationCountdown;

    public List<Vector2> ActiveEnvironmentFitnessData =>
        _activeTrainingEnvironment != null ? GetFitnessData(_activeTrainingEnvironment) : new List<Vector2>();

    protected ITrainingEnvironment ActiveTrainingEnvironment => _activeTrainingEnvironment;

    /// <summary>The best performing agent from the last completed generation.</summary>
    protected TAgentBody CurrentBestAgent { get; private set; }

    /// <summary>The simulation's seed, which the networks, and anything else random about training, start from.</summary>
    public int Seed => _parameters.Seed;

    private void Start()
    {
        AgentsPool = new AgentsPool<TAgentBody>(_parameters);

        if (_startingPopulation != null)
        {
            PopulationFile.PopulationData population =
                PopulationFile.FromJson(_startingPopulation.text, _parameters.LayerParams, out string error);

            if (population != null)
                ApplyPopulation(population);
            else
                Debug.LogError($"{name}: can't start from {_startingPopulation.name}: {error}. Starting from random networks instead");
        }

        _stagnantGenerationCountdown = _stagnantGenerationThreshold;

        OnlyShowBestAgents.OnValueChanged += HandleOnlyShowBestAgentsChanged;

        OnStart();

        ITrainingEnvironment trainingEnvironment = GetTrainingEnvironment();

        if (trainingEnvironment == null)
        {
            Debug.LogError($"{name}: no training environment to train in, training won't start");
            return;
        }

        SetActiveTrainingEnvironment(trainingEnvironment);

        // Show any history from the starting population
        OnFitnessDataUpdated?.Invoke();

        SpawnAgents();

        TrainingTask().Forget();
    }

    protected virtual void OnDestroy()
    {
        OnlyShowBestAgents.OnValueChanged -= HandleOnlyShowBestAgentsChanged;
    }

    #region Subclass hooks

    /// <summary>Called on Start, after the agents pool is created and before the agents are spawned.</summary>
    protected virtual void OnStart() { }

    /// <summary>The environment training starts in.</summary>
    protected abstract ITrainingEnvironment GetTrainingEnvironment();

    /// <summary>The environment to switch to once training stagnates. Defaults to staying where we are.</summary>
    protected virtual ITrainingEnvironment GetNextTrainingEnvironment() => _activeTrainingEnvironment;

    /// <summary>Create the body for one agent. The base class assigns it to the entity and resets it.</summary>
    protected abstract TAgentBody CreateAgentBody(AgentEntity<TAgentBody> agentEntity, int agentIndex);

    /// <summary>Move an agent to the environment's start and reset its state ready for a new generation.</summary>
    protected virtual void ResetAgent(TAgentBody agentBody, ITrainingEnvironment environment)
    {
        Transform startTransform = environment.StartTransform;

        agentBody.transform.SetPositionAndRotation(startTransform.position, startTransform.rotation);
        agentBody.ResetBody();
    }

    /// <summary>Called before each generation starts simulating.</summary>
    protected virtual void OnGenerationStarted() { }

    /// <summary>Called once when an agent stops being active during a generation.</summary>
    protected virtual void OnAgentCompleted(TAgentBody agentBody) { }

    /// <summary>Show or hide an agent. Defaults to toggling every renderer on the agent.</summary>
    protected virtual void SetAgentVisible(TAgentBody agentBody, bool visible)
    {
        foreach (Renderer agentRenderer in agentBody.GetComponentsInChildren<Renderer>(true))
        {
            agentRenderer.enabled = visible;
        }
    }

    /// <summary>Step the physics world after the agents have been updated. Physics2D runs in Script mode.</summary>
    protected virtual void SimulatePhysics(float deltaTime)
    {
        Physics2D.SyncTransforms();
        Physics2D.Simulate(deltaTime);
    }

    #endregion

    private void SpawnAgents()
    {
        int agentIndex = 1;

        foreach (AgentEntity<TAgentBody> agentEntity in AgentsPool.AgentEntities)
        {
            TAgentBody agentBody = CreateAgentBody(agentEntity, agentIndex);

            agentEntity.AssignBody(agentBody);
            ResetAgent(agentBody, _activeTrainingEnvironment);

            agentIndex++;
        }
    }

    protected virtual async UniTask TrainingTask()
    {
        // Wait a couple frames to make sure everything's setup that needs to be
        await UniTask.DelayFrame(2, cancellationToken: destroyCancellationToken);

        while (GenerationIndex < _maxGenerations)
        {
            await TrainingGeneration();

            await UniTask.DelayFrame(5, cancellationToken: destroyCancellationToken);

            CompleteGeneration();
        }

        // TRAINING FINISHED - Save the best performing agent to the output perceptron
        ExportBestAgent();
    }

    /// <summary>Simulate the current generation until every agent has stopped being active.</summary>
    protected async UniTask TrainingGeneration()
    {
        OnGenerationStarted();

        List<AgentEntity<TAgentBody>> agentEntities = AgentsPool.AgentEntities;
        HashSet<AgentEntity<TAgentBody>> completedAgents = new HashSet<AgentEntity<TAgentBody>>();
        float lastFrameTime = Time.realtimeSinceStartup;

        while (completedAgents.Count < agentEntities.Count)
        {
            bool agentCompletedThisFrame = false;

            TickMarker.Begin();

            // Update the perceptrons of all active agents
            foreach (AgentEntity<TAgentBody> agentEntity in agentEntities)
            {
                if (completedAgents.Contains(agentEntity))
                    continue;

                if (agentEntity.AgentBody.IsActive == false)
                {
                    completedAgents.Add(agentEntity);
                    agentCompletedThisFrame = true;

                    OnAgentCompleted(agentEntity.AgentBody);

                    continue;
                }

                agentEntity.UpdateBrain();

                MoveMarker.Begin();
                agentEntity.AgentBody.UpdateWithTime(Time.fixedDeltaTime);
                MoveMarker.End();
            }

            PhysicsMarker.Begin();
            SimulatePhysics(Time.fixedDeltaTime);
            PhysicsMarker.End();

            TickMarker.End();

            bool isFrameDue = Time.realtimeSinceStartup - lastFrameTime > MaxTimeBetweenFrames;

            if (_yieldEveryFrame || (_yieldEveryAgent && agentCompletedThisFrame) || isFrameDue)
            {
                await UniTask.DelayFrame(1, PlayerLoopTiming.FixedUpdate, destroyCancellationToken);
                lastFrameTime = Time.realtimeSinceStartup;
            }
        }
    }

    /// <summary>Record the generation's fitness, check for stagnation, then cull, repopulate and reset the agents.</summary>
    private void CompleteGeneration()
    {
        ITrainingEnvironment trainingEnvironment = _activeTrainingEnvironment;
        List<Vector2> fitnessData = GetFitnessData(trainingEnvironment);

        _lastGenerationStandings = AgentsPool.AgentEntities.OrderByDescending(agent => agent.Fitness).ToList();
        _lastGeneration = _lastGenerationStandings.Select(agent => new PopulationFile.Entry(agent.Perceptron, agent.Fitness)).ToList();
        _lastGenerationIndex = GenerationIndex;

        AgentEntity<TAgentBody> bestAgentEntity = _lastGenerationStandings[0];
        float maxFitness = bestAgentEntity.Fitness;
        CurrentBestAgent = bestAgentEntity.AgentBody;

        // Check if the simulation has stagnated
        if (maxFitness <= fitnessData[^1].y)
            _stagnantGenerationCountdown--;
        else
            _stagnantGenerationCountdown = _stagnantGenerationThreshold;

        bool stagnated = _stagnantGenerationCountdown <= 0;

        GenerationIndex++;

        ITrainingEnvironment nextTrainingEnvironment = trainingEnvironment;

        if (stagnated)
        {
            nextTrainingEnvironment = GetNextTrainingEnvironment();
            _stagnantGenerationCountdown = _stagnantGenerationThreshold;
        }

        // Log the best fitness for this training environment
        fitnessData.Add(new Vector2(fitnessData.Count, maxFitness));
        _history.Add(new PopulationFile.GenerationRecord(_lastGenerationIndex, CourseName(trainingEnvironment), maxFitness));
        OnFitnessDataUpdated?.Invoke();

        // Cull and repopulate, mutating more the longer training has gone without a new best
        float stagnation = _stagnantGenerationThreshold > 0
            ? 1f - _stagnantGenerationCountdown / (float)_stagnantGenerationThreshold
            : 0f;

        AgentsPool.ApplySurvivalCurve();
        AgentsPool.Repopulate(GenerationIndex, stagnation);

        bool loadedPopulation = _pendingPopulation != null;

        if (loadedPopulation)
        {
            ApplyPopulation(_pendingPopulation);
            _pendingPopulation = null;
        }

        SetActiveTrainingEnvironment(nextTrainingEnvironment);

        if (loadedPopulation)
            OnFitnessDataUpdated?.Invoke();

        foreach (AgentEntity<TAgentBody> agentEntity in AgentsPool.AgentEntities)
        {
            ResetAgent(agentEntity.AgentBody, _activeTrainingEnvironment);
        }

        UpdateAgentsVisibility();
    }

    #region Saving and loading populations

    public bool SavePopulation(out string message)
    {
        if (_lastGeneration.Count == 0)
        {
            message = "Nothing to save until the first generation finishes";
            return false;
        }

        string folder = PopulationFile.DefaultFolder;
        string fileName = $"{GetType().Name.Replace("AgentTrainer", "")}_gen{_lastGenerationIndex}_{DateTime.Now:yyyy-MM-dd_HHmmss}.json";
        string path = Path.Combine(folder, fileName);

        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, PopulationFile.ToJson(GetType().Name, _lastGenerationIndex, _parameters.LayerParams, _history, _lastGeneration));
        }
        catch (Exception exception)
        {
            message = $"Couldn't save: {exception.Message}";
            return false;
        }

#if UNITY_EDITOR
        // Import it straight away, so it can be dragged onto a trainer's Starting Population
        if (path.StartsWith(Application.dataPath))
            AssetDatabase.ImportAsset("Assets" + path.Substring(Application.dataPath.Length).Replace('\\', '/'));
#endif

        message = $"Saved generation {_lastGenerationIndex} to {fileName}";
        return true;
    }

    public bool LoadPopulation(string path, out string message)
    {
        string json;

        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception exception)
        {
            message = $"Couldn't read {Path.GetFileName(path)}: {exception.Message}";
            return false;
        }

        PopulationFile.PopulationData population = PopulationFile.FromJson(json, _parameters.LayerParams, out string error);

        if (population == null)
        {
            message = $"Can't load {Path.GetFileName(path)}: {error}";
            return false;
        }

        _pendingPopulation = population;

        string history = population.history.Length > 0 ? $" and {population.history.Length} generations of history" : "";
        message = $"Loaded {population.agents.Length} agents{history} from {Path.GetFileName(path)}. They take over from the next generation";
        return true;
    }

    /// <summary>
    /// Give every agent a network from the file, best first, repeating from the top if the file has fewer. Training
    /// carries on from the generation after the saved one, with the file's fitness history in place of this run's.
    /// </summary>
    private void ApplyPopulation(PopulationFile.PopulationData population)
    {
        List<AgentEntity<TAgentBody>> agentEntities = AgentsPool.AgentEntities;

        for (int i = 0; i < agentEntities.Count; i++)
        {
            PopulationFile.AgentData agent = population.agents[i % population.agents.Length];
            agentEntities[i].AssignBrain(PopulationFile.CreatePerceptron(agent, _parameters.LayerParams));
        }

        // The saved generation has already run and is in the history, so these agents run as the next one. This
        // also carries on the mutation schedule from where it was saved
        if (population.generation >= 0)
            GenerationIndex = population.generation + 1;

        if (population.history.Length > 0)
        {
            _history.Clear();
            _history.AddRange(population.history);

            _fitnessData.Clear();

            foreach (PopulationFile.GenerationRecord record in _history)
            {
                List<Vector2> fitnessData = GetFitnessData(record.course);
                fitnessData.Add(new Vector2(fitnessData.Count, record.bestFitness));
            }
        }

        // Give the loaded agents a full run at improving before the course changes
        _stagnantGenerationCountdown = _stagnantGenerationThreshold;
    }

    #endregion

    private void ExportBestAgent()
    {
        if (_lastGenerationStandings.Count == 0)
            return;

        if (_outputPerceptron == null)
        {
            Debug.LogWarning($"{name}: training finished but no output perceptron is assigned, the best agent was not saved");
            return;
        }

        AgentEntity<TAgentBody> bestPerformingAgent = _lastGenerationStandings[0];

        _outputPerceptron.SerialPerceptron = bestPerformingAgent.Perceptron.ExportPerceptron();

#if UNITY_EDITOR
        EditorUtility.SetDirty(_outputPerceptron);
#endif
    }

    private void SetActiveTrainingEnvironment(ITrainingEnvironment trainingEnvironment)
    {
        _activeTrainingEnvironment = trainingEnvironment;

        // Make sure the environment has a fitness history to plot from the first generation
        GetFitnessData(trainingEnvironment);
    }

    private List<Vector2> GetFitnessData(ITrainingEnvironment trainingEnvironment) =>
        GetFitnessData(CourseName(trainingEnvironment));

    private List<Vector2> GetFitnessData(string course)
    {
        if (_fitnessData.TryGetValue(course, out List<Vector2> fitnessData) == false)
        {
            fitnessData = new List<Vector2> { Vector2.zero };
            _fitnessData.Add(course, fitnessData);
        }

        return fitnessData;
    }

    private static string CourseName(ITrainingEnvironment trainingEnvironment) => trainingEnvironment.CourseName;

    private void HandleOnlyShowBestAgentsChanged(bool previousValue, bool onlyShowBestAgents)
    {
        UpdateAgentsVisibility();
    }

    private void UpdateAgentsVisibility()
    {
        if (AgentsPool == null)
            return;

        if (OnlyShowBestAgents)
        {
            HashSet<AgentEntity<TAgentBody>> bestAgents = _lastGenerationStandings
                .Take(Mathf.Clamp(_parameters.PopulationCount / 10, 1, 10)).ToHashSet();

            foreach (AgentEntity<TAgentBody> agentEntity in AgentsPool.AgentEntities)
            {
                SetAgentVisible(agentEntity.AgentBody, bestAgents.Contains(agentEntity));
            }
        }
        else
        {
            foreach (AgentEntity<TAgentBody> agentEntity in AgentsPool.AgentEntities)
            {
                SetAgentVisible(agentEntity.AgentBody, true);
            }
        }
    }
}
