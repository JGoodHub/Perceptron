using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class TrackCircuit : MonoBehaviour, ITrainingEnvironment
{
    [SerializeField] private Transform _startTransform;
    [SerializeField] private List<TrackTile> _trackTiles;

    // The track's centre line, through the tiles in order, and the distance along it to each point
    private Vector2[] _pathPoints;
    private float[] _pathDistances;

    public Transform StartTransform => _startTransform;

    /// <summary>World length of the track's centre line, from the first tile to the last.</summary>
    public float Length => _pathDistances.Length > 0 ? _pathDistances[^1] : 0f;

    private void Awake()
    {
        _pathPoints = _trackTiles.Select(tile => (Vector2)tile.transform.position).ToArray();
        _pathDistances = new float[_pathPoints.Length];

        for (int i = 1; i < _pathPoints.Length; i++)
            _pathDistances[i] = _pathDistances[i - 1] + Vector2.Distance(_pathPoints[i - 1], _pathPoints[i]);
    }

    public bool IsAlignedToTrack(Transform target)
    {
        for (int i = 0; i < _trackTiles.Count; i++)
            if (_trackTiles[i].InsideBounds(target.position))
                return _trackTiles[i].IsAlignedWithTrack(target);

        return false;
    }

    public int GetCurrentTrackTile(Transform target)
    {
        for (int i = 0; i < _trackTiles.Count; i++)
            if (_trackTiles[i].InsideBounds(target.position))
                return i;

        return -1;
    }

    /// <summary>
    /// How far along the track a position is, from 0 at the first tile to 1 at the last. Only the segment the car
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

    public List<Vector3> GetTrackPath()
    {
        return _trackTiles.Select(tile => tile.transform.position).ToList();
    }
}
