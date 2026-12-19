using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GoodHub.Core.Runtime;
using UnityEngine;
using UnityEngine.UI;

public class GraphWindow : Window
{
    [SerializeField] private Text _generationText;
    [SerializeField] private Text _bestFitnessText;
    [SerializeField] private Text _nextEnvText;
    [SerializeField] private GraphElement _graph;
    [Space]
    [SerializeField] private Toggle _yieldEveryFrameToggle;
    [SerializeField] private Toggle _yieldEveryAgentToggle;
    [SerializeField] private Toggle _onlyShowBestAgentsToggle;

    private IAgentTrainer _trainer;

    protected override void OnInitialised()
    {
        // Works with whichever trainer (car, drone, ...) is running in the scene
        _trainer = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
            .Where(behaviour => behaviour.isActiveAndEnabled)
            .OfType<IAgentTrainer>()
            .First();

        _graph.Initialise("Fitness Graph", "Generation", 20, "Fitness", 20);

        _yieldEveryFrameToggle.onValueChanged.AddListener(EveryFrameToggleChanged);
        _yieldEveryFrameToggle.isOn = _trainer.YieldEveryFrame;

        _yieldEveryAgentToggle.onValueChanged.AddListener(EveryAgentToggleChanged);
        _yieldEveryAgentToggle.isOn = _trainer.YieldEveryAgent;

        _onlyShowBestAgentsToggle.onValueChanged.AddListener(OnlyShowBestAgentsToggleChanged);
        _onlyShowBestAgentsToggle.isOn = _trainer.OnlyShowBestAgents;

        UpdateGraphBodyData();

        _trainer.OnFitnessDataUpdated += UpdateGraphBodyData;

        OnWindowClosed += Cleanup;
    }

    private void EveryFrameToggleChanged(bool value)
    {
        _trainer.YieldEveryFrame = value;
    }

    private void EveryAgentToggleChanged(bool value)
    {
        _trainer.YieldEveryAgent = value;
    }

    private void OnlyShowBestAgentsToggleChanged(bool value)
    {
        _trainer.OnlyShowBestAgents.Value = value;
    }

    private void UpdateGraphBodyData()
    {
        List<Vector2> activeEnvironmentFitnessData = _trainer.ActiveEnvironmentFitnessData;

        _generationText.text = $"Generation: {activeEnvironmentFitnessData.Count}";
        _bestFitnessText.text = $"Best Fitness: {activeEnvironmentFitnessData.Select(item => item.y).DefaultIfEmpty().Max()}";
        _nextEnvText.text = $"Next Env: {_trainer.StagnantGenerationCountdown}";

        _graph.SetBodyData(activeEnvironmentFitnessData);
    }

    private void Cleanup(Window closedWindow)
    {
        _trainer.OnFitnessDataUpdated -= UpdateGraphBodyData;
    }
}