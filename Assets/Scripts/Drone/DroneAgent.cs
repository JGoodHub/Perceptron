using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A drone with two swivelling thrusters that flies its training environment's route, reaching each point in turn.
/// Its run is complete once it has reached every point; the quicker it does that, the higher it scores.
/// </summary>
public class DroneAgent : MonoBehaviour, IAgentBody
{
    public enum DroneState
    {
        Flying,
        Completed,
        OutOfBounds,
        Stalled,
        TimedOut
    }

    [Serializable]
    private class Thruster
    {
        [SerializeField] private Transform _pivot;
        [SerializeField] private Transform _forcePosition;
        [SerializeField] private SpriteRenderer _exhaustSprite;
        [Space]
        [SerializeField] private float _maxThrust;
        [Tooltip("How fast the thruster swivels, in degrees per second")]
        [SerializeField] private float _maxRotation;
        [Tooltip("How far the thruster can swivel either way from its rest angle, in degrees")]
        [SerializeField] private float _maxAngle = 90f;

        private float _angle;
        private float _targetAngle;
        private float _thrust;

        /// <summary>How far the thruster is swivelled, -1 to 1 of its max angle.</summary>
        public float NormalisedAngle => _maxAngle > 0f ? _angle / _maxAngle : 0f;

        /// <summary>Current thrust, 0 to 1 of the max thrust.</summary>
        public float Thrust => _thrust;

        public void ResetThruster()
        {
            _angle = 0f;
            _targetAngle = 0f;
            _thrust = 0f;

            _pivot.localRotation = Quaternion.identity;
            UpdateExhaust();
        }

        /// <param name="angle">Angle to swivel towards, -1 to 1 of the max angle.</param>
        /// <param name="thrust">Thrust, 0 to 1 of the max thrust.</param>
        public void SetInputs(float angle, float thrust)
        {
            _targetAngle = Mathf.Clamp(angle, -1f, 1f) * _maxAngle;
            _thrust = Mathf.Clamp01(thrust);
        }

        public void Apply(Rigidbody2D body, float deltaTime)
        {
            _angle = Mathf.MoveTowards(_angle, _targetAngle, _maxRotation * deltaTime);
            _pivot.localRotation = Quaternion.Euler(0f, 0f, _angle);

            body.AddForceAtPosition(_forcePosition.up * (_thrust * _maxThrust), _forcePosition.position, ForceMode2D.Force);

            UpdateExhaust();
        }

        public void Stop()
        {
            _thrust = 0f;
            UpdateExhaust();
        }

        private void UpdateExhaust()
        {
            if (_exhaustSprite == null)
                return;

            Color colour = _exhaustSprite.color;
            colour.a = _thrust;
            _exhaustSprite.color = colour;
        }
    }

    public const int InputCount = 14;
    public const int OutputCount = 4;

    // Speed, spin and distance that read as a full (±1) input
    private const float SpeedForFullInput = 20f;
    private const float SpinForFullInput = 360f;
    private const float DistanceForFullInput = 20f;

    [SerializeField] private Rigidbody2D _rigidbody;
    [Tooltip("The body's resistance to spinning. The drone has no colliders for Unity to work it out from, and Unity's default of 1 lets the thrusters spin it thousands of degrees a second")]
    [SerializeField] private float _inertia = 15f;

    [SerializeField] private Thruster _leftThruster;
    [SerializeField] private Thruster _rightThruster;
    [Tooltip("Shown once a run ends without reaching every point")]
    [SerializeField] private GameObject _deadIcon;
    [Tooltip("Shown on the best drone from the last generation")]
    [SerializeField] private GameObject _bestIcon;
    [Space]
    [Tooltip("How long a drone can fly for in each generation before it's stopped")]
    [SerializeField] private float _maxLifetime = 60f;
    [Tooltip("Seconds a drone can fly without getting any closer to its next point before it's stopped")]
    [SerializeField] private float _stallTimeout = 4f;
    [Header("Fitness")]
    [Tooltip("Speed the ideal time for a route is worked out at: the route's length over this speed. It only scales the fitness; a quicker run always scores higher")]
    [SerializeField] private float _referenceSpeed = 10f;
    [Tooltip("Fitness bonus, in percent of the route, for a drone that didn't finish but flew at the reference speed. It ranks the quicker of two drones that got about as far higher; keep it small or it rewards rushing")]
    [SerializeField] private float _paceBonus = 1f;

    private DroneTrainingEnvironment _environment;

    // Reused every step so sensing allocates nothing
    private readonly float[] _inputActivations = new float[InputCount];

    private DroneState _state;
    private float _timeAlive;
    private float _timeLimit = float.PositiveInfinity;
    private bool _isBestAgent;

    // The point being flown to, the route distance up to the last point reached and the length of the leg to the
    // next, and the furthest along the route the drone has been and when. Cached so the fitness stays the same if
    // the environment makes a new route before the agents are reset.
    private int _targetIndex;
    private float _routeLength;
    private float _completedDistance;
    private float _legLength;
    private float _progressDistance;
    private float _timeAtBestProgress;

    public DroneState State => _state;

    public bool IsActive => _state == DroneState.Flying;

    /// <summary>Seconds flown this run; the time to fly the whole route once it's complete.</summary>
    public float TimeAlive => _timeAlive;

    /// <summary>The route the drone flies. Set it before <see cref="ResetBody"/>.</summary>
    public void SetEnvironment(DroneTrainingEnvironment environment)
    {
        _environment = environment;
    }

    /// <summary>Stop the drone once it has flown this many seconds. ResetBody clears the limit.</summary>
    public void SetTimeLimit(float seconds)
    {
        _timeLimit = seconds;
    }

    public void SetBestAgent(bool isBestAgent)
    {
        _isBestAgent = isBestAgent;

        UpdateIcons();
    }

    public void ResetBody()
    {
        _state = DroneState.Flying;
        _timeAlive = 0f;
        _timeLimit = float.PositiveInfinity;

        // The drone has just been moved to the start, so move the physics body there too
        _rigidbody.simulated = true;
        _rigidbody.inertia = _inertia;
        _rigidbody.position = transform.position;
        _rigidbody.rotation = transform.eulerAngles.z;
        _rigidbody.linearVelocity = Vector2.zero;
        _rigidbody.angularVelocity = 0f;

        _leftThruster.ResetThruster();
        _rightThruster.ResetThruster();

        bool hasRoute = _environment != null && _environment.Points.Count > 0;

        _targetIndex = 0;
        _routeLength = hasRoute ? _environment.RouteLength : 0f;
        _completedDistance = 0f;
        _legLength = hasRoute ? Vector2.Distance(transform.position, _environment.Points[0]) : 0f;
        _progressDistance = 0f;
        _timeAtBestProgress = 0f;

        UpdateIcons();
    }

    public void UpdateWithTime(float deltaTime)
    {
        if (IsActive == false)
            return;

        _timeAlive += deltaTime;

        UpdateRouteProgress();

        if (_state == DroneState.Flying)
        {
            if (_environment != null && _environment.IsOutOfBounds(transform.position))
                _state = DroneState.OutOfBounds;
            else if (_timeAlive - _timeAtBestProgress > _stallTimeout)
                _state = DroneState.Stalled;
            else if (_timeAlive >= Mathf.Min(_maxLifetime, _timeLimit))
                _state = DroneState.TimedOut;
        }

        if (_state == DroneState.Flying)
        {
            _leftThruster.Apply(_rigidbody, deltaTime);
            _rightThruster.Apply(_rigidbody, deltaTime);
        }
        else
        {
            EndRun();
        }

        UpdateIcons();
    }

    /// <summary>A skull on a drone whose run ended early, a crown on last generation's best, both kept upright.</summary>
    private void UpdateIcons()
    {
        bool crashed = _state != DroneState.Flying && _state != DroneState.Completed;

        _deadIcon.SetActive(crashed && _isBestAgent == false);
        _bestIcon.SetActive(_isBestAgent);

        _deadIcon.transform.rotation = Quaternion.identity;
        _bestIcon.transform.rotation = Quaternion.identity;
    }

    /// <summary>Move on to the next point once the current one is reached, and track how far along the route the drone is.</summary>
    private void UpdateRouteProgress()
    {
        if (_environment == null || _environment.Points.Count == 0)
            return;

        IReadOnlyList<Vector2> points = _environment.Points;
        Vector2 position = transform.position;
        float distance = Vector2.Distance(position, points[_targetIndex]);

        if (distance <= _environment.ReachRadius)
        {
            _completedDistance += _legLength;
            _targetIndex++;

            if (_targetIndex >= points.Count)
            {
                _state = DroneState.Completed;
                _progressDistance = _completedDistance;
                _timeAtBestProgress = _timeAlive;
                return;
            }

            _legLength = Vector2.Distance(points[_targetIndex - 1], points[_targetIndex]);
            distance = Vector2.Distance(position, points[_targetIndex]);
        }

        // How far along this leg the drone has got: how much closer it is to the point than the leg is long,
        // reaching the whole leg at the edge of the reach radius
        float reachableLength = _legLength - _environment.ReachRadius;
        float legProgress = reachableLength > 0f ? Mathf.Clamp01((_legLength - distance) / reachableLength) : 1f;
        float progressDistance = _completedDistance + legProgress * _legLength;

        if (progressDistance > _progressDistance)
        {
            _progressDistance = progressDistance;
            _timeAtBestProgress = _timeAlive;
        }
    }

    /// <summary>Cut the thrusters and freeze the drone where its run ended, rather than let it drift off.</summary>
    private void EndRun()
    {
        _leftThruster.Stop();
        _rightThruster.Stop();

        _rigidbody.linearVelocity = Vector2.zero;
        _rigidbody.angularVelocity = 0f;
        _rigidbody.simulated = false;
    }

    /// <summary>
    /// Everything is measured from the drone's point of view, so a route flown in any direction looks the same:
    /// 0: spin, 1-2: velocity x/y, 3-4: which way is world up (x/y), 5-8: each thruster's angle and thrust,
    /// 9-10: direction to the next point (x/y), 11: distance to it, 12-13: direction of the leg after it (x/y).
    /// </summary>
    /// <returns>The drone's own inputs array: the next call overwrites it.</returns>
    public float[] GetInputActivations()
    {
        float[] inputs = _inputActivations;

        // Some inputs are only set while there's a point or a leg after it to aim at
        Array.Clear(inputs, 0, inputs.Length);

        Vector2 localVelocity = transform.InverseTransformDirection(_rigidbody.linearVelocity);
        Vector2 localUp = transform.InverseTransformDirection(Vector3.up);

        inputs[0] = Mathf.Clamp(_rigidbody.angularVelocity / SpinForFullInput, -1f, 1f);
        inputs[1] = Mathf.Clamp(localVelocity.x / SpeedForFullInput, -1f, 1f);
        inputs[2] = Mathf.Clamp(localVelocity.y / SpeedForFullInput, -1f, 1f);
        inputs[3] = localUp.x;
        inputs[4] = localUp.y;
        inputs[5] = _leftThruster.NormalisedAngle;
        inputs[6] = _leftThruster.Thrust;
        inputs[7] = _rightThruster.NormalisedAngle;
        inputs[8] = _rightThruster.Thrust;

        if (_environment != null && _targetIndex < _environment.Points.Count)
        {
            IReadOnlyList<Vector2> points = _environment.Points;
            Vector2 target = points[_targetIndex];
            Vector2 toTarget = target - (Vector2)transform.position;
            Vector2 localToTarget = transform.InverseTransformDirection(toTarget);

            inputs[9] = localToTarget.normalized.x;
            inputs[10] = localToTarget.normalized.y;
            inputs[11] = Mathf.Clamp01(toTarget.magnitude / DistanceForFullInput);

            // Knowing where it goes next lets the drone line up for the following leg
            if (_targetIndex + 1 < points.Count)
            {
                Vector2 localNextLeg = transform.InverseTransformDirection(points[_targetIndex + 1] - target);

                inputs[12] = localNextLeg.normalized.x;
                inputs[13] = localNextLeg.normalized.y;
            }
        }

        return inputs;
    }

    /// <summary>0/2: where to swivel the left/right thruster to, 1/3: how hard it thrusts (-1 is off, 1 is full).</summary>
    public void ActionOutputs(float[] outputs)
    {
        _leftThruster.SetInputs(outputs[0], (outputs[1] + 1f) / 2f);
        _rightThruster.SetInputs(outputs[2], (outputs[3] + 1f) / 2f);
    }

    /// <summary>
    /// Scored as a <see cref="CourseFitness"/>: a drone that didn't finish scores how far along the route it got,
    /// 0 to 100 percent, plus up to <see cref="_paceBonus"/> for getting there quickly. One that reached every
    /// point scores 200 plus about 100 times the route's ideal time over its own, so it outranks every drone that
    /// didn't, and a quicker run always ranks higher.
    /// </summary>
    public float GetFitness()
    {
        if (_routeLength <= 0f)
            return 0f;

        float idealTime = _routeLength / _referenceSpeed;

        if (_state == DroneState.Completed)
            return CourseFitness.Finished(idealTime, _timeAlive);

        // Average speed along the route up to the furthest point reached, as a fraction of the reference speed
        float pace = _timeAtBestProgress > 0f ? _progressDistance / (_referenceSpeed * _timeAtBestProgress) : 0f;

        return CourseFitness.Unfinished(_progressDistance / _routeLength, pace, _paceBonus);
    }
}
