using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A race track on a randomly generated course around this object, from a start to a finish line. The road is drawn
/// from the racing pack's road tiles, laid along the course as strips, and walled in all round: along both kerbs,
/// behind the start and past the finish line.
/// </summary>
public class TrackCircuit : MonoBehaviour, ITrainingEnvironment
{
    [Header("Course")]
    [Tooltip("How the courses are made. The track manager picks the seed of each")]
    [SerializeField] private TrackPathGenerator.Settings _course = new TrackPathGenerator.Settings();

    [Header("Track")]
    [Tooltip("Width of the track from the outside of one kerb to the outside of the other")]
    [SerializeField] private float _width = 2.25f;
    [Tooltip("How far in from the outside of each kerb its wall runs, and the wall's thickness either side of that " +
             "line. A car touching the wall has crashed")]
    [SerializeField] private float _wallInset = 0.06f;
    [SerializeField] private float _wallThickness = 0.06f;
    [Tooltip("How far along the road the cars start, from the wall that closes it off behind them")]
    [SerializeField] private float _startRunUp = 1.5f;
    [Tooltip("How far before the end of the road the finish line is")]
    [SerializeField] private float _finishRunOut = 1f;

    [Header("Sprites")]
    [Tooltip("The road tiles laid across the track, left to right, repeated along it. Their textures need Wrap " +
             "Mode Repeat along the track, as each is tiled along it")]
    [SerializeField] private Sprite _leftKerbSprite;
    [SerializeField] private Sprite _roadSprite;
    [SerializeField] private Sprite _rightKerbSprite;
    [Tooltip("The finish line tiles, left to right")]
    [SerializeField] private Sprite _finishLeftSprite;
    [SerializeField] private Sprite _finishSprite;
    [SerializeField] private Sprite _finishRightSprite;
    [Tooltip("Marking on the road where the cars start")]
    [SerializeField] private Sprite _startSprite;
    [SerializeField] private int _sortingOrder = 1;

    private const float AlignedDotThreshold = -0.6f;

    // How far in front of the road the cars start, towards the camera, so they and their trails draw over it
    private const float StartDepth = 1f;

    // The course's centre line, end to end, in this object's space and in world space, and the part from the start
    // to the finish line that progress is measured along, with the distance along it to each point
    private Vector2[] _localLine;
    private Vector2[] _centreLine;
    private Vector2[] _pathPoints;
    private float[] _pathDistances;

    private int _trackSeed;
    private Transform _startTransform;
    private Transform _generatedRoot;
    private readonly List<Material> _materials = new List<Material>();

    // Edit mode preview of the first track, and the seed it's from
    private Vector2[] _previewLine;
    private int _previewSeed;

    public Transform StartTransform => _startTransform;

    /// <summary>World length of the track's centre line, from the start to the finish line.</summary>
    public float Length => _pathDistances is { Length: > 0 } ? _pathDistances[^1] : 0f;

    /// <summary>The area the road covers in the world, kerbs included.</summary>
    public Bounds Bounds { get; private set; }

    /// <summary>Changes every time a new track is made, so a best lap time can be tied to the track it was set on.</summary>
    public int Version { get; private set; }

    /// <summary>What the current track is like to drive.</summary>
    public TrackPathGenerator.Shape Shape { get; private set; }

    /// <summary>Each track gets its own line in the fitness history, named for the seed it was made from.</summary>
    public string CourseName => $"Track {_trackSeed}";

    private void OnDestroy()
    {
        foreach (Material material in _materials)
            Destroy(material);
    }

    /// <summary>Replace the track with a new random one, from the next seed.</summary>
    public void GenerateNextTrack()
    {
        GenerateTrack(_trackSeed + 1);
    }

    #region Driving

    /// <summary>
    /// Whether a car is on the track and facing the way the track runs, not back the way it came.
    /// </summary>
    /// <param name="segmentIndex">The segment of the track the car is on, as tracked by
    /// <see cref="GetNormalisedDistanceAlongTrack"/>.</param>
    public bool IsAlignedToTrack(Transform target, int segmentIndex) =>
        IsAlignedToTrack(target.position, target.up, segmentIndex);

    /// <inheritdoc cref="IsAlignedToTrack(Transform, int)"/>
    /// <param name="position">Where the target is.</param>
    /// <param name="up">The way the target faces, its transform's up.</param>
    public bool IsAlignedToTrack(Vector2 position, Vector2 up, int segmentIndex)
    {
        if (_pathPoints.Length < 2)
            return false;

        segmentIndex = Mathf.Clamp(segmentIndex, 0, _pathPoints.Length - 2);

        Vector2 segmentStart = _pathPoints[segmentIndex];
        Vector2 segment = _pathPoints[segmentIndex + 1] - segmentStart;

        float t = segment.sqrMagnitude > 0f
            ? Mathf.Clamp01(Vector2.Dot(position - segmentStart, segment) / segment.sqrMagnitude)
            : 0f;

        if (Vector2.Distance(segmentStart + segment * t, position) > _width / 2f)
            return false;

        return Vector2.Dot(segment.normalized, up) > AlignedDotThreshold;
    }

    /// <summary>
    /// How far along the track a position is, from 0 at the start to 1 at the finish line. Only the segment the car
    /// was last on and the ones either side of it are searched, so progress follows the track in order and can't
    /// jump to a later stretch that passes close by on the other side of a wall.
    /// </summary>
    /// <param name="segmentIndex">The segment the car was on, starting at 0; updated to the one it's on now.</param>
    public float GetNormalisedDistanceAlongTrack(Vector2 position, ref int segmentIndex)
    {
        int lastSegment = _pathPoints.Length - 2;

        if (lastSegment < 0 || Length <= 0f)
            return 0f;

        int firstSearched = Mathf.Clamp(segmentIndex - 1, 0, lastSegment);
        int lastSearched = Mathf.Clamp(segmentIndex + 1, 0, lastSegment);

        float closestSqrDistance = float.MaxValue;
        float closestDistanceAlong = 0f;
        int closestSegment = segmentIndex;

        for (int i = firstSearched; i <= lastSearched; i++)
        {
            Vector2 segmentStart = _pathPoints[i];
            Vector2 segment = _pathPoints[i + 1] - segmentStart;

            float t = segment.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(position - segmentStart, segment) / segment.sqrMagnitude)
                : 0f;

            float sqrDistance = (segmentStart + segment * t - position).sqrMagnitude;

            if (sqrDistance < closestSqrDistance)
            {
                closestSqrDistance = sqrDistance;
                closestDistanceAlong = _pathDistances[i] + segment.magnitude * t;
                closestSegment = i;
            }
        }

        segmentIndex = closestSegment;

        return Mathf.Clamp01(closestDistanceAlong / Length);
    }

    #endregion

    #region Generating

    /// <summary>Replace the track with the one made from the seed.</summary>
    public void GenerateTrack(int seed)
    {
        _trackSeed = seed;

        _localLine = TrackPathGenerator.Generate(seed, _course, out bool meetsSettings, out TrackPathGenerator.Shape shape);
        Shape = shape;

        if (meetsSettings == false)
        {
            Debug.LogWarning($"{name}: no track from seed {seed} could run {_course.Length.x} long without coming " +
                $"within {_course.MinClearance} of itself, using the longest one ({shape.Length:0} long)");
        }

        _centreLine = new Vector2[_localLine.Length];
        for (int i = 0; i < _localLine.Length; i++)
            _centreLine[i] = transform.TransformPoint(_localLine[i]);

        Bounds bounds = new Bounds(_centreLine[0], Vector3.zero);
        foreach (Vector2 point in _centreLine)
            bounds.Encapsulate(point);

        bounds.Expand(_width);
        Bounds = bounds;

        BuildPath(out Vector2 startPoint, out Vector2 startDirection, out Vector2 finishPoint, out Vector2 finishDirection);

        if (_generatedRoot != null)
            Destroy(_generatedRoot.gameObject);

        foreach (Material material in _materials)
            Destroy(material);

        _materials.Clear();

        _generatedRoot = new GameObject("Generated").transform;
        _generatedRoot.SetParent(transform, false);

        // The road and walls are built in this object's space, as they're under it
        Vector2[] rights = RightDirections(_localLine);

        BuildRoad(rights);
        BuildWalls(rights);
        BuildFinishLine(finishPoint, finishDirection);
        BuildStart(startPoint, startDirection);

        Version++;
    }

    /// <summary>The part of the centre line progress is measured along: from the start to the finish line.</summary>
    private void BuildPath(out Vector2 startPoint, out Vector2 startDirection, out Vector2 finishPoint,
        out Vector2 finishDirection)
    {
        int count = _centreLine.Length;
        float[] distances = new float[count];

        for (int i = 1; i < count; i++)
            distances[i] = distances[i - 1] + Vector2.Distance(_centreLine[i - 1], _centreLine[i]);

        float startDistance = Mathf.Clamp(_startRunUp, 0f, distances[^1]);
        float finishDistance = Mathf.Clamp(distances[^1] - _finishRunOut, startDistance, distances[^1]);

        PointAt(distances, startDistance, out startPoint, out startDirection, out int afterStart);
        PointAt(distances, finishDistance, out finishPoint, out finishDirection, out int afterFinish);

        List<Vector2> points = new List<Vector2> { startPoint };
        List<float> pathDistances = new List<float> { 0f };

        for (int i = afterStart; i < afterFinish; i++)
        {
            points.Add(_centreLine[i]);
            pathDistances.Add(distances[i] - startDistance);
        }

        points.Add(finishPoint);
        pathDistances.Add(finishDistance - startDistance);

        _pathPoints = points.ToArray();
        _pathDistances = pathDistances.ToArray();
    }

    /// <summary>
    /// The point the given distance along the centre line, the way the line runs there, and the first point of the
    /// line past it.
    /// </summary>
    private void PointAt(float[] distances, float distance, out Vector2 point, out Vector2 direction, out int next)
    {
        next = 1;

        while (next < distances.Length - 1 && distances[next] < distance)
            next++;

        Vector2 from = _centreLine[next - 1];
        Vector2 to = _centreLine[next];
        float segmentLength = distances[next] - distances[next - 1];
        float t = segmentLength > 0f ? Mathf.Clamp01((distance - distances[next - 1]) / segmentLength) : 0f;

        point = Vector2.Lerp(from, to, t);
        direction = (to - from).normalized;

        // A point of the line right on this one adds nothing after it
        if (distances[next] <= distance)
            next++;
    }

    /// <summary>The direction to the right of the track at each point of the centre line, as a car drives along.</summary>
    private static Vector2[] RightDirections(Vector2[] line)
    {
        int count = line.Length;
        Vector2[] rights = new Vector2[count];

        for (int i = 0; i < count; i++)
        {
            Vector2 forward = (line[Mathf.Min(i + 1, count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
            rights[i] = new Vector2(forward.y, -forward.x);
        }

        return rights;
    }

    /// <summary>
    /// The road as three strips side by side, each the width of one tile with its sprite repeated along it: the left
    /// kerb, the road, then the right kerb, so it looks like the tiles it replaces.
    /// </summary>
    private void BuildRoad(Vector2[] rights)
    {
        float tileSize = _width / 3f;
        float left = -_width / 2f;

        BuildStrip("LeftKerb", _leftKerbSprite, rights, left, left + tileSize, tileSize);
        BuildStrip("Road", _roadSprite, rights, left + tileSize, left + tileSize * 2f, tileSize);
        BuildStrip("RightKerb", _rightKerbSprite, rights, left + tileSize * 2f, -left, tileSize);
    }

    /// <summary>
    /// A strip from one side offset to the other, the full length of the course, with the sprite's texture across it
    /// and repeated along it. The repeats are spaced along the strip's own middle so they don't bunch on the inside
    /// of a bend.
    /// </summary>
    private void BuildStrip(string stripName, Sprite sprite, Vector2[] rights, float fromOffset, float toOffset,
        float tileLength)
    {
        if (sprite == null)
            return;

        Vector2[] line = _localLine;
        int count = line.Length;
        float middleOffset = (fromOffset + toOffset) / 2f;

        // Stay half a texel in from the texture's sides, so filtering doesn't blend in the opposite side
        Texture2D texture = sprite.texture;
        float uInset = 0.5f / texture.width;

        Vector3[] vertices = new Vector3[count * 2];
        Vector2[] uvs = new Vector2[vertices.Length];
        Color32[] colours = new Color32[vertices.Length];
        int[] triangles = new int[(count - 1) * 6];

        float along = 0f;

        for (int i = 0; i < count; i++)
        {
            if (i > 0)
                along += Vector2.Distance(line[i - 1] + rights[i - 1] * middleOffset, line[i] + rights[i] * middleOffset);

            float v = along / tileLength;

            vertices[i * 2] = line[i] + rights[i] * fromOffset;
            vertices[i * 2 + 1] = line[i] + rights[i] * toOffset;
            uvs[i * 2] = new Vector2(uInset, v);
            uvs[i * 2 + 1] = new Vector2(1f - uInset, v);
            colours[i * 2] = colours[i * 2 + 1] = new Color32(255, 255, 255, 255);
        }

        for (int i = 0; i < count - 1; i++)
        {
            int t = i * 6;
            int v = i * 2;

            triangles[t] = v;
            triangles[t + 1] = v + 2;
            triangles[t + 2] = v + 1;
            triangles[t + 3] = v + 1;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        Mesh mesh = new Mesh { name = stripName };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();

        Material material = new Material(Shader.Find("Sprites/Default")) { mainTexture = texture };
        _materials.Add(material);

        GameObject strip = new GameObject(stripName);
        strip.transform.SetParent(_generatedRoot, false);
        strip.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer meshRenderer = strip.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.sortingOrder = _sortingOrder;
    }

    /// <summary>
    /// A wall all the way round the road: along the left kerb, across the end, back along the right kerb and across
    /// the start. It's a trigger on the Environment layer, which the cars see and crash into.
    /// </summary>
    private void BuildWalls(Vector2[] rights)
    {
        GameObject walls = new GameObject("Walls") { layer = LayerMask.NameToLayer("Environment") };
        walls.transform.SetParent(_generatedRoot, false);

        Vector2[] line = _localLine;
        float offset = _width / 2f - _wallInset;
        List<Vector2> points = new List<Vector2>(line.Length * 2 + 1);

        for (int i = 0; i < line.Length; i++)
            points.Add(line[i] - rights[i] * offset);

        for (int i = line.Length - 1; i >= 0; i--)
            points.Add(line[i] + rights[i] * offset);

        points.Add(points[0]);

        EdgeCollider2D wall = walls.AddComponent<EdgeCollider2D>();
        wall.isTrigger = true;
        wall.edgeRadius = _wallThickness;
        wall.SetPoints(points);
    }

    /// <summary>The finish line across the track, a trigger the cars finish on, and the finish tiles under it.</summary>
    private void BuildFinishLine(Vector2 position, Vector2 direction)
    {
        GameObject finish = new GameObject("FinishLine") { layer = LayerMask.NameToLayer("Finish"), tag = "Finish" };
        finish.transform.SetParent(_generatedRoot, false);
        finish.transform.SetPositionAndRotation(OnRoad(position), FacingRotation(direction));

        float tileSize = _width / 3f;

        BoxCollider2D line = finish.AddComponent<BoxCollider2D>();
        line.isTrigger = true;
        line.size = new Vector2(_width, tileSize * 0.48f);

        AddTile(finish.transform, "Left", _finishLeftSprite, new Vector2(-tileSize, 0f), tileSize);
        AddTile(finish.transform, "Middle", _finishSprite, Vector2.zero, tileSize);
        AddTile(finish.transform, "Right", _finishRightSprite, new Vector2(tileSize, 0f), tileSize);
    }

    /// <summary>Where the cars start, facing along the track, with the start marking under them.</summary>
    private void BuildStart(Vector2 position, Vector2 direction)
    {
        if (_startTransform == null)
        {
            _startTransform = new GameObject("Start").transform;
            _startTransform.SetParent(transform, false);
        }

        _startTransform.SetPositionAndRotation(new Vector3(position.x, position.y, transform.position.z - StartDepth),
            FacingRotation(direction));

        GameObject marking = new GameObject("StartMarking");
        marking.transform.SetParent(_generatedRoot, false);
        marking.transform.SetPositionAndRotation(OnRoad(position), _startTransform.rotation);

        AddTile(marking.transform, "Marking", _startSprite, Vector2.zero, _width / 3f);
    }

    /// <summary>One tile, the size of a strip's tile, drawn over the road.</summary>
    private void AddTile(Transform parent, string tileName, Sprite sprite, Vector2 localPosition, float size)
    {
        if (sprite == null)
            return;

        GameObject tile = new GameObject(tileName);
        tile.transform.SetParent(parent, false);
        tile.transform.localPosition = localPosition;

        SpriteRenderer spriteRenderer = tile.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = sprite;
        spriteRenderer.sortingOrder = _sortingOrder + 1;

        // The tile tracks laid these a unit apart; scaling by the size keeps the slight overlap they had
        tile.transform.localScale = Vector3.one * size;
    }

    /// <summary>A point on the track at the depth of the road.</summary>
    private Vector3 OnRoad(Vector2 point) => new Vector3(point.x, point.y, transform.position.z);

    /// <summary>
    /// Turned in the plane of the track only, to face the direction. A car's graphics are layered towards the camera
    /// along its own z, so a turn that flipped it over, as one from straight up to straight down can, would put them
    /// behind it.
    /// </summary>
    private static Quaternion FacingRotation(Vector2 direction) =>
        Quaternion.LookRotation(Vector3.forward, new Vector3(direction.x, direction.y, 0f));

    #endregion

    #region Preview

    private void OnValidate()
    {
        _previewLine = null;
    }

    private void OnDrawGizmos()
    {
        Vector2[] line = _centreLine;

        // Outside play mode, preview the first track: the one from the simulation's seed
        if (Application.isPlaying == false)
        {
            int seed = TrackManager.FirstTrackSeed();

            if (_previewLine == null || _previewSeed != seed)
            {
                _previewSeed = seed;

                Vector2[] localLine = TrackPathGenerator.Generate(seed, _course, out _);
                _previewLine = new Vector2[localLine.Length];

                for (int i = 0; i < localLine.Length; i++)
                    _previewLine[i] = transform.TransformPoint(localLine[i]);
            }

            line = _previewLine;
        }

        if (line == null || line.Length < 2)
            return;

        Gizmos.color = new Color(1f, 1f, 0f, 0.6f);
        Gizmos.DrawWireCube(transform.position, _course.Area);

        Vector2[] rights = RightDirections(line);
        float halfWidth = _width / 2f;

        for (int i = 0; i < line.Length - 1; i++)
        {
            Gizmos.color = Color.white;
            Gizmos.DrawLine(line[i], line[i + 1]);

            Gizmos.color = new Color(1f, 0.5f, 0.2f);
            Gizmos.DrawLine(line[i] - rights[i] * halfWidth, line[i + 1] - rights[i + 1] * halfWidth);
            Gizmos.DrawLine(line[i] + rights[i] * halfWidth, line[i + 1] + rights[i + 1] * halfWidth);
        }

        Gizmos.color = Color.green;
        Gizmos.DrawSphere(line[0], 0.25f);
        Gizmos.color = Color.red;
        Gizmos.DrawSphere(line[^1], 0.25f);
    }

    #endregion
}
