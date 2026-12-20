using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Where the drones train: a route of random points, placed in an area around this object, that each drone flies
/// through in order from the starting point. Every drone in a generation flies the same route.
/// </summary>
public class DroneTrainingEnvironment : MonoBehaviour, ITrainingEnvironment
{
    [SerializeField] private Transform _startingPoint;

    [Header("Route")]
    [Tooltip("Seed for the first route; each new route uses the next seed")]
    [SerializeField] private int _seed;
    [SerializeField] private int _pointCount = 10;
    [Tooltip("Size of the area, centred on this object, that the points are placed in")]
    [SerializeField] private Vector2 _area = new Vector2(30f, 18f);
    [Tooltip("Shortest distance from one point to the next, and from the start to the first point")]
    [SerializeField] private float _minPointSpacing = 6f;
    [Tooltip("Shortest distance from a point to every other point and the start, so no two rings overlap. " +
             "Never less than a ring's width")]
    [SerializeField] private float _minPointSeparation = 5f;
    [Tooltip("How close a drone has to get to a point for it to count as reached")]
    [SerializeField] private float _reachRadius = 1.5f;
    [Tooltip("How far outside the area a drone can stray before its run ends")]
    [SerializeField] private float _boundsMargin = 4f;

    [Header("Markers")]
    [SerializeField] private Color _firstPointColour = new Color(0.3f, 0.9f, 1f);
    [SerializeField] private Color _lastPointColour = new Color(1f, 0.5f, 0.2f);
    [SerializeField] private Color _routeLineColour = new Color(1f, 1f, 1f, 0.25f);
    [SerializeField] private float _routeLineWidth = 0.08f;
    [SerializeField] private int _markerSortingOrder = -10;
    [Tooltip("Height of the number in each ring, in world units")]
    [SerializeField] private float _numberSize = 1.5f;

    private readonly List<Vector2> _points = new List<Vector2>();
    private int _routeSeed;
    private Transform _markersRoot;

    private static Sprite _ringSprite;
    private static Sprite _lineSprite;

    public Transform StartTransform => _startingPoint != null ? _startingPoint : transform;

    /// <summary>The points to fly through, in order.</summary>
    public IReadOnlyList<Vector2> Points => _points;

    public float ReachRadius => _reachRadius;

    /// <summary>Length of the route in straight lines, from the starting point through every point in order.</summary>
    public float RouteLength { get; private set; }

    /// <summary>Changes every time a new route is made, so a best time can be tied to the route it was set on.</summary>
    public int RouteVersion { get; private set; }

    private void Awake()
    {
        GenerateRoute(_seed);
    }

    /// <summary>Replace the route with a new random one, from the next seed.</summary>
    public void GenerateNextRoute()
    {
        GenerateRoute(_routeSeed + 1);
    }

    public bool IsOutOfBounds(Vector2 position)
    {
        Vector2 offset = position - (Vector2)transform.position;
        Vector2 limit = _area / 2f + Vector2.one * _boundsMargin;

        return Mathf.Abs(offset.x) > limit.x || Mathf.Abs(offset.y) > limit.y;
    }

    private void GenerateRoute(int seed)
    {
        _routeSeed = seed;

        BuildRoute(seed, _points);

        RouteLength = 0f;
        Vector2 previous = StartTransform.position;

        foreach (Vector2 point in _points)
        {
            RouteLength += Vector2.Distance(previous, point);
            previous = point;
        }

        RouteVersion++;

        BuildMarkers();
    }

    /// <summary>
    /// Random points in the area. Each is at least the minimum spacing from the one before, so every leg is a real
    /// flight, and at least the minimum separation from all the others and the start, so no rings overlap.
    /// </summary>
    private void BuildRoute(int seed, List<Vector2> points)
    {
        const int maxAttempts = 500;

        System.Random random = new System.Random(seed);

        points.Clear();

        Vector2 centre = transform.position;
        Vector2 start = StartTransform.position;
        Vector2 previous = start;
        float separation = Mathf.Max(_minPointSeparation, _reachRadius * 2f);

        for (int i = 0; i < _pointCount; i++)
        {
            // If no candidate meets both distances (the area is too crowded), keep the one that comes closest
            Vector2 best = centre;
            float bestScore = float.MinValue;

            for (int attempt = 0; attempt < maxAttempts && bestScore < 1f; attempt++)
            {
                Vector2 candidate = centre + new Vector2(
                    ((float)random.NextDouble() - 0.5f) * _area.x,
                    ((float)random.NextDouble() - 0.5f) * _area.y);

                float nearest = Vector2.Distance(start, candidate);

                foreach (Vector2 point in points)
                    nearest = Mathf.Min(nearest, Vector2.Distance(point, candidate));

                // 1 or more when both distances are met
                float score = Mathf.Min(
                    Vector2.Distance(previous, candidate) / Mathf.Max(_minPointSpacing, 0.001f),
                    nearest / separation);

                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            points.Add(best);
            previous = best;
        }
    }

    #region Markers

    /// <summary>A ring the size of the reach radius on each point, coloured first to last, joined by a faint line.</summary>
    private void BuildMarkers()
    {
        if (_markersRoot != null)
            Destroy(_markersRoot.gameObject);

        _markersRoot = new GameObject("RouteMarkers").transform;
        _markersRoot.SetParent(transform, false);

        Vector2 previous = StartTransform.position;

        for (int i = 0; i < _points.Count; i++)
        {
            Vector2 point = _points[i];

            CreateLine(previous, point);

            float t = _points.Count > 1 ? i / (float)(_points.Count - 1) : 0f;
            Color colour = Color.Lerp(_firstPointColour, _lastPointColour, t);

            SpriteRenderer ring = CreateMarker($"Point_{i + 1}", GetRingSprite(), colour);
            ring.transform.position = point;
            ring.transform.localScale = Vector3.one * (_reachRadius * 2f);

            CreateNumber(i + 1, point, colour);

            previous = point;
        }
    }

    private void CreateLine(Vector2 from, Vector2 to)
    {
        Vector2 direction = to - from;

        SpriteRenderer line = CreateMarker("Line", GetLineSprite(), _routeLineColour);
        line.transform.position = (from + to) / 2f;
        line.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        line.transform.localScale = new Vector3(direction.magnitude, _routeLineWidth, 1f);
    }

    /// <summary>The point's place in the route, in the middle of its ring.</summary>
    private void CreateNumber(int number, Vector2 position, Color colour)
    {
        GameObject label = new GameObject($"Number_{number}");
        label.transform.SetParent(_markersRoot, false);
        label.transform.position = position;

        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.text = number.ToString();
        text.fontSize = _numberSize * 10f; // A world-space TextMeshPro's font size is ten times its size in units
        text.fontStyle = FontStyles.Bold;
        text.color = colour;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = Vector2.one * (_reachRadius * 2f);
        text.sortingOrder = _markerSortingOrder + 1;
    }

    private SpriteRenderer CreateMarker(string markerName, Sprite sprite, Color colour)
    {
        GameObject marker = new GameObject(markerName);
        marker.transform.SetParent(_markersRoot, false);

        SpriteRenderer spriteRenderer = marker.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = sprite;
        spriteRenderer.color = colour;
        spriteRenderer.sortingOrder = _markerSortingOrder;

        return spriteRenderer;
    }

    /// <summary>A white ring one unit across, drawn into a texture so the scene needs no art for it.</summary>
    private static Sprite GetRingSprite()
    {
        if (_ringSprite != null)
            return _ringSprite;

        const int size = 64;
        const float ringWidth = 4f;

        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[size * size];
        float centre = (size - 1) / 2f;
        float outerRadius = size / 2f - 1f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), new Vector2(centre, centre));
                float alpha = Mathf.Clamp01(outerRadius - distance) * Mathf.Clamp01(distance - (outerRadius - ringWidth));

                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();

        _ringSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);

        return _ringSprite;
    }

    /// <summary>A white square one unit across, stretched into lines.</summary>
    private static Sprite GetLineSprite()
    {
        if (_lineSprite != null)
            return _lineSprite;

        Texture2D texture = Texture2D.whiteTexture;
        _lineSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width);

        return _lineSprite;
    }

    #endregion

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(transform.position, _area);

        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.5f);
        Gizmos.DrawWireCube(transform.position, _area + Vector2.one * (_boundsMargin * 2f));

        // Outside play mode, preview the first route
        List<Vector2> points = Application.isPlaying ? _points : new List<Vector2>();

        if (Application.isPlaying == false)
            BuildRoute(_seed, points);

        Vector2 previous = StartTransform.position;

        for (int i = 0; i < points.Count; i++)
        {
            float t = points.Count > 1 ? i / (float)(points.Count - 1) : 0f;
            Gizmos.color = Color.Lerp(_firstPointColour, _lastPointColour, t);

            Gizmos.DrawLine(previous, points[i]);
            Gizmos.DrawWireSphere(points[i], _reachRadius);

#if UNITY_EDITOR
            // In play mode the markers carry the numbers
            if (Application.isPlaying == false)
            {
                GUIStyle style = new GUIStyle(UnityEditor.EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
                style.normal.textColor = Gizmos.color;
                UnityEditor.Handles.Label(points[i], (i + 1).ToString(), style);
            }
#endif

            previous = points[i];
        }
    }
}
