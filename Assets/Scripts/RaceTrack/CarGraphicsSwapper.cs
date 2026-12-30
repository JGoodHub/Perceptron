using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

public class CarGraphicsSwapper : MonoBehaviour
{
    public enum DefinedColour
    {
        BLACK,
        RED,
        YELLOW,
        GREEN,
        BLUE,
    }

    [Serializable]
    public class ColourSettings
    {
        public DefinedColour definedColour;
        public Sprite sprite;
        public Color lineColour;
    }

    [SerializeField] private Transform _root;

    [SerializeField] private SpriteRenderer _targetImage;
    [SerializeField] private LineRenderer _lineRenderer;

    [SerializeField] private GameObject _lightAccelerationLight;
    [SerializeField] private GameObject _mediumAccelerationLight;
    [SerializeField] private GameObject _heavyAccelerationLight;
    [SerializeField] private GameObject _brakeLights;

    [SerializeField] private GameObject _deadIcon;
    [SerializeField] private GameObject _currentBest;

    [SerializeField] private ColourSettings[] _colourSettings;
    [Space]
    [Tooltip("Shortest distance the car moves before its trail gets a new point. Logging a point every physics step " +
             "gives hundreds of points a second per car, which is slow to add and to draw")]
    [SerializeField] private float _trailPointSpacing = 0.1f;

    private Vector3 _lastTrailPoint;

    // What UpdateGraphics last showed, so it only touches the lights when one changes
    private bool _hasShownState;
    private bool _showingLightAcceleration;
    private bool _showingMediumAcceleration;
    private bool _showingHeavyAcceleration;
    private bool _showingBrakeLights;
    private bool _showingDeadIcon;
    private bool _showingCurrentBest;

    public void SetDepth(int depth)
    {
        _root.localPosition = new Vector3(0, 0, -depth);
    }

    public void SelectColourFromSeed(int seed)
    {
        ColourSettings colourSettings = _colourSettings[seed % _colourSettings.Length];

        _targetImage.sprite = colourSettings.sprite;

        Material lineMat = _lineRenderer.sharedMaterial = new Material(_lineRenderer.sharedMaterial);
        lineMat.color = colourSettings.lineColour;
    }

    public void ResetPositionHistory()
    {
        _lineRenderer.positionCount = 0;
        LogPosition(transform.position, true);
    }

    /// <summary>Add the car's position to its trail once it's far enough from the last point.</summary>
    /// <param name="position">The car's position, its transform's.</param>
    /// <param name="force">Add it however close it is, such as where the car stopped.</param>
    public void LogPosition(Vector3 position, bool force = false)
    {
        int index = _lineRenderer.positionCount;

        if (force == false && index > 0 && (position - _lastTrailPoint).sqrMagnitude < _trailPointSpacing * _trailPointSpacing)
            return;

        // Only the new point, as setting them all again every step gets slow on a long track
        _lineRenderer.positionCount = index + 1;
        _lineRenderer.SetPosition(index, position);
        _lastTrailPoint = position;
    }

    public void UpdateGraphics(float throttleInput, float brakingInput, bool isDead, bool isBest)
    {
        bool lightAcceleration = throttleInput >= 0f && throttleInput <= 0.35f;
        bool mediumAcceleration = throttleInput > 0.35f && throttleInput < 0.8f;
        bool heavyAcceleration = throttleInput >= 0.8f;
        bool brakeLights = brakingInput >= 0.1f;
        bool deadIcon = isDead && isBest == false;

        // Called every physics step for every car, and the lights rarely change between steps
        if (_hasShownState &&
            lightAcceleration == _showingLightAcceleration &&
            mediumAcceleration == _showingMediumAcceleration &&
            heavyAcceleration == _showingHeavyAcceleration &&
            brakeLights == _showingBrakeLights &&
            deadIcon == _showingDeadIcon &&
            isBest == _showingCurrentBest)
            return;

        _lightAccelerationLight.SetActive(lightAcceleration);
        _mediumAccelerationLight.SetActive(mediumAcceleration);
        _heavyAccelerationLight.SetActive(heavyAcceleration);

        _brakeLights.SetActive(brakeLights);

        _deadIcon.SetActive(deadIcon);
        _currentBest.SetActive(isBest);

        _hasShownState = true;
        _showingLightAcceleration = lightAcceleration;
        _showingMediumAcceleration = mediumAcceleration;
        _showingHeavyAcceleration = heavyAcceleration;
        _showingBrakeLights = brakeLights;
        _showingDeadIcon = deadIcon;
        _showingCurrentBest = isBest;
    }

    public void SetVisible(bool isVisible)
    {
        _root.gameObject.SetActive(isVisible);
        _lineRenderer.enabled = isVisible;
    }
}