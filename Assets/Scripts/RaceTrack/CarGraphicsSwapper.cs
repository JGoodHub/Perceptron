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
        LogPosition();
    }

    public void LogPosition()
    {
        // Only the new point, as setting them all again every step gets slow on a long track
        int index = _lineRenderer.positionCount;

        _lineRenderer.positionCount = index + 1;
        _lineRenderer.SetPosition(index, transform.position);
    }

    public void UpdateGraphics(float throttleInput, float brakingInput, bool isDead, bool isBest)
    {
        _lightAccelerationLight.SetActive(throttleInput >= 0f && throttleInput <= 0.35f);
        _mediumAccelerationLight.SetActive(throttleInput > 0.35f && throttleInput < 0.8f);
        _heavyAccelerationLight.SetActive(throttleInput >= 0.8f);

        _brakeLights.SetActive(brakingInput >= 0.1f);

        _deadIcon.SetActive(isDead && isBest == false);
        _currentBest.SetActive(isBest);
    }

    public void SetVisible(bool isVisible)
    {
        _root.gameObject.SetActive(isVisible);
        _lineRenderer.enabled = isVisible;
    }
}