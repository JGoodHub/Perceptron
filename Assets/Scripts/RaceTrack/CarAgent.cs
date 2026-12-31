using System;
using System.Collections.Generic;
using UnityEngine;

public class CarAgent : MonoBehaviour, IAgentBody
{
    [Serializable]
    public class ViewRay
    {
        public float Angle;
        public float MaxDistance;
    }

    [Serializable]
    public enum AgentState
    {
        Alive,
        Crashed,
        Timeout,
        Misaligned,
        Finished
    }

    [SerializeField] private List<ViewRay> _viewRays;
    [Tooltip("How many times a second of driving the car casts its view rays. Between casts it keeps the distances it last saw; its speed and turning are still read every step. 0 casts them every step")]
    [SerializeField] private float _viewRayChecksPerSecond = 15f;
    [Space]
    [SerializeField] private float _acceleration = 1;
    [SerializeField] private float _deceleration = 2;
    [SerializeField] private float _resistance = 0.5f;
    [Space]
    [SerializeField] private float _maxSpeed = 4;
    [SerializeField] private AnimationCurve _speedSteeringCurve;
    [Space]
    [SerializeField] private CarGraphicsSwapper _graphics;
    [SerializeField] private bool _playerControlled;
    [Space]
    [Tooltip("Seconds a car can drive without getting any further along the track before it's timed out")]
    [SerializeField] private float _stallTimeout = 3f;
    [Tooltip("Fitness bonus, in percent of the track, for a car that didn't finish but drove at full pace. It ranks the quicker of two cars that got about as far higher; keep it small or it rewards driving flat out into the first corner")]
    [SerializeField] private float _paceBonus = 1f;

    private float _throttleInput;
    private float _brakingInput;
    private float _steeringInput;

    private float _currentSpeed;
    private float _currentTurning;

    private AgentState _state;
    private float _timeAlive;
    private float _timeLimit = float.PositiveInfinity;
    private float _toSlowCountdown = 2f;

    // The track this run is on, where along it (0 to 1) the car started, and the furthest it has got and when
    private TrackCircuit _track;
    private int _trackSegment;
    private float _startProgress;
    private float _trackProgress;
    private float _timeAtBestProgress;

    private bool _isBestAgent;

    // Speed, turning and one distance per view ray, reused every step so sensing allocates nothing
    private float[] _inputActivations;

    // Seconds of driving until the view rays are cast again. 0 after ResetBody, so a car looks on its first step
    private float _timeToViewRayCheck;

    // Taken out of the physics world while the car is stopped, see HandleAgentCompleted
    private Rigidbody2D _rigidbody;

    public AgentState State => _state;

    public bool IsActive => _state == AgentState.Alive;

    /// <summary>Seconds driven this run; the lap time once the car has finished.</summary>
    public float TimeAlive => _timeAlive;

    public CarGraphicsSwapper Graphics => _graphics;

    private void Awake()
    {
        TryGetComponent(out _rigidbody);
    }

    public void InitialiseGraphics(int seed, int depth)
    {
        _graphics.SelectColourFromSeed(seed);
        _graphics.SetDepth(depth);
    }

    public void ResetBody()
    {
        // Called once the car is on the start line, so this measures where along the track the start is
        _track = TrackManager.Singleton.CurrentTrack;
        _trackSegment = 0;
        _startProgress = _track.GetNormalisedDistanceAlongTrack(transform.position, ref _trackSegment);
        _trackProgress = _startProgress;
        _timeAtBestProgress = 0f;

        _timeAlive = 0f;
        _timeLimit = float.PositiveInfinity;

        _state = AgentState.Alive;

        _currentSpeed = 0;
        _currentTurning = 0;

        _throttleInput = 0;
        _steeringInput = 0;

        _toSlowCountdown = 2f;

        _timeToViewRayCheck = 0f;

        if (_rigidbody != null)
            _rigidbody.simulated = true;

        _graphics.ResetPositionHistory();
    }

    /// <summary>Time the car out once it has driven this many seconds. ResetBody clears the limit.</summary>
    public void SetTimeLimit(float seconds)
    {
        _timeLimit = seconds;
    }

    public void SetControls(float steering, float throttle, float braking)
    {
        _steeringInput = steering;
        _throttleInput = throttle;
        _brakingInput = braking;
    }

    /// <summary>Each view ray's distance to a wall, 0 to 1 of its length, written into the array from the index given.</summary>
    private void WriteViewRayDistances(float[] distances, int startIndex)
    {
        Vector2 origin = transform.position;
        Vector3 up = transform.up;

        for (int i = 0; i < _viewRays.Count; i++)
        {
            Vector3 viewRayDirection = Quaternion.Euler(0, 0, -_viewRays[i].Angle) * up;

            float contactDistanceNormalised = 1f;

            const int layerMask = 256; // Environment

            RaycastHit2D raycastHit = Physics2D.Raycast(origin, viewRayDirection, _viewRays[i].MaxDistance, layerMask);

            if (raycastHit.collider != null)
                contactDistanceNormalised = raycastHit.distance / _viewRays[i].MaxDistance;

            distances[startIndex + i] = contactDistanceNormalised;
        }
    }

    public void UpdateWithTime(float deltaTime)
    {
        if (_state != AgentState.Alive)
            return;

        _currentSpeed += (_acceleration * _throttleInput * deltaTime);
        _currentSpeed -= (_deceleration * _brakingInput * deltaTime);
        _currentSpeed -= (_resistance * deltaTime);

        _currentSpeed = Mathf.Clamp(_currentSpeed, 0, _maxSpeed);

        _currentTurning = _speedSteeringCurve.Evaluate(_currentSpeed) * _steeringInput;
        transform.Rotate(Vector3.forward, _currentTurning * -1f * deltaTime);

        Vector3 up = transform.up;
        Vector3 translationVector = up * (_currentSpeed * deltaTime);
        transform.position += translationVector;

        Vector3 position = transform.position;

        _timeAlive += deltaTime;
        _timeToViewRayCheck -= deltaTime;

        float progress = _track.GetNormalisedDistanceAlongTrack(position, ref _trackSegment);

        if (progress > _trackProgress)
        {
            _trackProgress = progress;
            _timeAtBestProgress = _timeAlive;
        }

        if (_playerControlled == false)
        {
            if (_currentSpeed < 0.3f)
            {
                _toSlowCountdown -= deltaTime;
            }
            else
            {
                _toSlowCountdown = 2f;
            }

            if (_toSlowCountdown <= 0f)
            {
                _state = AgentState.Timeout;
            }

            // Driving around without getting any further, or too slow to matter this generation
            if (_timeAlive - _timeAtBestProgress > _stallTimeout || _timeAlive >= _timeLimit)
            {
                _state = AgentState.Timeout;
            }

            if (_track.IsAlignedToTrack(position, up, _trackSegment) == false)
            {
                _state = AgentState.Misaligned;
            }
        }

        _graphics.LogPosition(position);
        _graphics.UpdateGraphics(_throttleInput, _brakingInput, _state != AgentState.Alive, _isBestAgent);
    }

    /// <summary>Called by the trainer once, the step after the car stops.</summary>
    public void HandleAgentCompleted()
    {
        // A stopped car needs no physics, and its collider makes every other car's view rays slower: rays test each
        // collider near them before skipping ones on other layers. Called from the training loop rather than the
        // trigger that stopped it, so not during a physics step. ResetBody puts it back.
        if (_rigidbody != null)
            _rigidbody.simulated = false;

        // End the trail where the car stopped, however close that is to the last point
        _graphics.LogPosition(transform.position, true);
        _graphics.UpdateGraphics(_throttleInput, _brakingInput, _state != AgentState.Alive, _isBestAgent);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_state != AgentState.Alive)
            return;

        if (CompareTag(other.tag))
            return;

        if (other.CompareTag("Finish"))
        {
            _state = AgentState.Finished;
            return;
        }

        _state = AgentState.Crashed;
    }

    private void OnDrawGizmos()
    {
        return;

        foreach (ViewRay viewRay in _viewRays)
        {
            Gizmos.color = Color.green;

            Vector3 viewRayDirection = Quaternion.Euler(0, 0, -viewRay.Angle) * transform.up;
            float contactDistance = viewRay.MaxDistance;

            int layerMask = ~LayerMask.GetMask("Agents", "Finish");
            RaycastHit2D raycastHit = Physics2D.Raycast(transform.position, viewRayDirection, viewRay.MaxDistance, layerMask);

            if (raycastHit.collider != null)
            {
                contactDistance = raycastHit.distance;
                Gizmos.color = Color.red;
            }

            Gizmos.DrawRay(transform.position, viewRayDirection * contactDistance);
        }
    }

    public void SetBestAgent(bool isBestAgent)
    {
        _isBestAgent = isBestAgent;
    }

    /// <returns>The car's own inputs array: the next call overwrites it. The view ray distances in it are only
    /// updated <see cref="_viewRayChecksPerSecond"/> times a second.</returns>
    public float[] GetInputActivations()
    {
        _inputActivations ??= new float[2 + _viewRays.Count];

        _inputActivations[0] = _currentSpeed / _maxSpeed;
        _inputActivations[1] = _currentTurning / 120;

        if (_timeToViewRayCheck <= 0f)
        {
            WriteViewRayDistances(_inputActivations, 2);

            // Carry over how far past the due time this check was, so checks average out at the rate asked for
            _timeToViewRayCheck = _viewRayChecksPerSecond > 0f ? _timeToViewRayCheck + 1f / _viewRayChecksPerSecond : 0f;
        }

        return _inputActivations;
    }

    public void ActionOutputs(float[] outputs)
    {
        _steeringInput = outputs[0]; // -1 to 1
        _throttleInput = Mathf.Clamp01(outputs[1]); // clamped 0 to 1
        _brakingInput = Mathf.Clamp(outputs[1], -1f, 0f) * -1f; //  clamped -1 to 0 and inverted
    }

    /// <summary>
    /// Scored as a <see cref="CourseFitness"/>: a car that didn't finish scores how far it got, 0 to 100 percent of
    /// the track, plus up to <see cref="_paceBonus"/> for getting there quickly. A finisher scores 200 plus about
    /// 100 times the track's ideal lap time over its own, so it outranks every car that didn't finish, and a
    /// quicker lap always ranks higher.
    /// </summary>
    public float GetFitness()
    {
        if (_track == null)
            return 0f;

        // The whole centre line at top speed
        float idealLapTime = _track.Length / _maxSpeed;

        if (_state == AgentState.Finished)
            return CourseFitness.Finished(idealLapTime, _timeAlive);

        // Average speed along the track from the start to the furthest point reached, as a fraction of top speed
        float pace = _timeAtBestProgress > 0f
            ? (_trackProgress - _startProgress) * idealLapTime / _timeAtBestProgress
            : 0f;

        return CourseFitness.Unfinished(_trackProgress, pace, _paceBonus);
    }
}