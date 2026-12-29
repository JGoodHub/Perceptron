using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The panel down the right of the screen: how training is going, the fitness graph and the simulation controls.
/// The world camera is narrowed to the rest of the screen, so the panel never covers the simulation.
/// Works with whichever trainer (car, drone, ...) is running in the scene.
/// </summary>
public class TrainingInspector : MonoBehaviour
{
    [Tooltip("Share of the screen's width the panel takes, from the right edge")]
    [Range(0.1f, 0.5f)]
    [SerializeField] private float _width = 0.25f;
    [SerializeField] private RectTransform _panel;
    [Tooltip("The camera that shows the simulation. The main camera if empty")]
    [SerializeField] private Camera _worldCamera;

    [Header("Progress")]
    [SerializeField] private TMP_Text _titleText;
    [SerializeField] private TMP_Text _generationText;
    [Tooltip("Agents still going this generation, out of all of them")]
    [SerializeField] private TMP_Text _agentsAliveText;
    [SerializeField] private TMP_Text _bestFitnessText;
    [SerializeField] private TMP_Text _lastFitnessText;
    [SerializeField] private TMP_Text _nextCourseText;
    [SerializeField] private FitnessGraph _fitnessGraph;

    [Header("Simulation")]
    [SerializeField] private Toggle _yieldEveryFrameToggle;
    [SerializeField] private Toggle _yieldEveryAgentToggle;
    [SerializeField] private Toggle _onlyShowBestAgentsToggle;

    [Header("Population")]
    [SerializeField] private Button _savePopulationButton;
    [SerializeField] private Button _loadPopulationButton;
    [SerializeField] private TMP_Text _populationStatusText;
    [SerializeField] private Color _statusColour = new Color(0.54f, 0.58f, 0.63f);
    [SerializeField] private Color _errorColour = new Color(0.9f, 0.33f, 0.29f);

    private IAgentTrainer _trainer;

    // The counts on show, so the text is only rebuilt when they change
    private int _shownActiveAgents = -1;
    private int _shownAgents = -1;

    private void Awake()
    {
        ApplyWidth();
    }

    private void OnValidate()
    {
        if (_panel != null)
            _panel.anchorMin = new Vector2(1f - _width, 0f);
    }

    private void Start()
    {
        _trainer = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
            .Where(behaviour => behaviour.isActiveAndEnabled)
            .OfType<IAgentTrainer>()
            .FirstOrDefault();

        if (_trainer == null)
        {
            _titleText.text = "No trainer running";
            _yieldEveryFrameToggle.interactable = false;
            _yieldEveryAgentToggle.interactable = false;
            _onlyShowBestAgentsToggle.interactable = false;
            _savePopulationButton.interactable = false;
            _loadPopulationButton.interactable = false;
            _fitnessGraph.SetData(new List<Vector2>());
            return;
        }

        _titleText.text = Regex.Replace(((MonoBehaviour)_trainer).name, "(?<=[a-z])(?=[A-Z])", " ");

        _yieldEveryFrameToggle.SetIsOnWithoutNotify(_trainer.YieldEveryFrame);
        _yieldEveryFrameToggle.onValueChanged.AddListener(value => _trainer.YieldEveryFrame = value);

        _yieldEveryAgentToggle.SetIsOnWithoutNotify(_trainer.YieldEveryAgent);
        _yieldEveryAgentToggle.onValueChanged.AddListener(value => _trainer.YieldEveryAgent = value);

        _onlyShowBestAgentsToggle.SetIsOnWithoutNotify(_trainer.OnlyShowBestAgents.Value);
        _onlyShowBestAgentsToggle.onValueChanged.AddListener(value => _trainer.OnlyShowBestAgents.Value = value);

        _savePopulationButton.onClick.AddListener(SavePopulation);
        _loadPopulationButton.onClick.AddListener(LoadPopulation);

        _trainer.OnFitnessDataUpdated += Refresh;
        Refresh();
    }

    private void Update()
    {
        if (_trainer == null)
            return;

        // Agents stop all through a generation, so unlike the rest this can't wait for the end of one
        int activeAgents = _trainer.ActiveAgentCount;
        int agents = _trainer.AgentCount;

        if (activeAgents == _shownActiveAgents && agents == _shownAgents)
            return;

        _shownActiveAgents = activeAgents;
        _shownAgents = agents;
        _agentsAliveText.text = $"{activeAgents} / {agents}";
    }

    private void OnDestroy()
    {
        if (_trainer != null)
            _trainer.OnFitnessDataUpdated -= Refresh;
    }

    private void ApplyWidth()
    {
        _panel.anchorMin = new Vector2(1f - _width, 0f);
        _panel.anchorMax = Vector2.one;

        Camera worldCamera = _worldCamera != null ? _worldCamera : Camera.main;

        if (worldCamera != null)
            worldCamera.rect = new Rect(0f, 0f, 1f - _width, 1f);
    }

    private void SavePopulation()
    {
        bool saved = _trainer.SavePopulation(out string message);
        ShowPopulationStatus(message, saved);
    }

    private void LoadPopulation()
    {
        string path = PickPopulationFile();

        if (path == null)
            return;

        bool loaded = _trainer.LoadPopulation(path, out string message);
        ShowPopulationStatus(message, loaded);
    }

    private string PickPopulationFile()
    {
#if UNITY_EDITOR
        string path = UnityEditor.EditorUtility.OpenFilePanel("Load population", PopulationFile.DefaultFolder, "json");
        return string.IsNullOrEmpty(path) ? null : path;
#else
        // A build has no file picker, so load the most recent save
        DirectoryInfo folder = new DirectoryInfo(PopulationFile.DefaultFolder);
        FileInfo newest = folder.Exists
            ? folder.GetFiles("*.json").OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault()
            : null;

        if (newest == null)
        {
            ShowPopulationStatus($"No saved populations in {folder.FullName}", false);
            return null;
        }

        return newest.FullName;
#endif
    }

    private void ShowPopulationStatus(string message, bool succeeded)
    {
        _populationStatusText.text = message;
        _populationStatusText.color = succeeded ? _statusColour : _errorColour;
    }

    private void Refresh()
    {
        List<Vector2> fitnessData = _trainer.ActiveEnvironmentFitnessData;
        bool hasData = fitnessData.Count > 0;

        _generationText.text = _trainer.GenerationIndex.ToString();
        _bestFitnessText.text = hasData ? fitnessData.Max(point => point.y).ToString("0.0") : "-";
        _lastFitnessText.text = hasData ? fitnessData[fitnessData.Count - 1].y.ToString("0.0") : "-";
        _nextCourseText.text = $"{_trainer.StagnantGenerationCountdown} generations";

        _fitnessGraph.SetData(fitnessData);
    }
}
