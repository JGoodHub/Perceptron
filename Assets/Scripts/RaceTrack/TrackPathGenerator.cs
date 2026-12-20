using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Makes random race tracks that run from one end to the other: a run of straights and corners winding about an
/// area without coming back too close to itself. Corners of all sizes turn left and right about equally, with
/// straights of all lengths between them, so the cars learn to drive fast, to brake and to steer both ways.
/// <para>The track is laid a corner and a straight at a time, picking from a few random ones the one that leaves
/// the most room ahead and keeps the turning even. When there's no room for any, the last few are taken up and
/// others tried.</para>
/// </summary>
public static class TrackPathGenerator
{
    [Serializable]
    public class Settings
    {
        [Tooltip("Size of the area the track's centre line stays inside")]
        public Vector2 Area = new Vector2(19f, 13.5f);

        [Tooltip("Shortest and longest the track can be along its centre line")]
        public Vector2 Length = new Vector2(45f, 55f);

        [Tooltip("Shortest and longest straight between two corners")]
        public Vector2 StraightLengths = new Vector2(1f, 8f);

        [Tooltip("Shortest straight at each end, for the cars to get going on and for the finish line")]
        public float EndStraight = 4f;

        [Tooltip("Smallest and largest radius of a corner's centre line")]
        public Vector2 CornerRadii = new Vector2(1.6f, 4.5f);

        [Tooltip("Least and most one corner turns, in degrees")]
        public Vector2 CornerAngles = new Vector2(30f, 150f);

        [Tooltip("Distance between the points of the centre line")]
        public float Spacing = 0.2f;

        [Tooltip("Shortest distance between the centre lines of two separate stretches of track")]
        public float MinClearance = 3f;

        [Header("Balance")]
        [Tooltip("Length of the longest straight to look for")]
        public float LongestStraight = 6f;

        [Tooltip("Turning, in degrees, to look for in corners tighter than Tight Radius")]
        public float TightTurning = 270f;

        [Tooltip("Corners with a radius below this count as tight")]
        public float TightRadius = 3f;

        [Tooltip("Least share of all the turning to look for each way, left and right")]
        [Range(0f, 0.5f)]
        public float TurnBalance = 0.4f;

        [Tooltip("Tracks tried before settling for the best balanced one found")]
        public int MaxAttempts = 30;
    }

    /// <summary>What a track is like to drive: how long its longest straight is and how it turns.</summary>
    public struct Shape
    {
        public float Length;
        public float LongestStraight;

        /// <summary>Degrees turned in corners tighter than the tight radius, either way.</summary>
        public float TightTurning;

        /// <summary>Degrees turned left and right in all.</summary>
        public float LeftTurning;
        public float RightTurning;

        public override string ToString() =>
            $"length {Length:0}, longest straight {LongestStraight:0.0}, tight turning {TightTurning:0}°, " +
            $"left {LeftTurning:0}°, right {RightTurning:0}°";
    }

    // Corners tried at each step of a track, and the most laid and taken up again in one go at a track
    private const int CandidatesPerCorner = 10;
    private const int MaxPlacements = 300;

    // How far ahead to look for open track, and how finely. Past Enough Room, more room ahead counts for nothing
    private const float LookAhead = 20f;
    private const float LookAheadStep = 0.5f;
    private const float EnoughRoom = 8f;

    // How much a corner that evens out the turning left and right counts for, as metres of room ahead, and the most
    // added at random to each corner's ranking so tracks vary
    private const float EvenTurningBonus = 6f;
    private const float RankingJitter = 3f;

    // Radius past which the track counts as straight
    private const float StraightRadius = 15f;

    /// <summary>
    /// The centre line of a track from its start to its end, as points the spacing apart, inside the area centred on
    /// (0, 0).
    /// </summary>
    /// <param name="meetsSettings">False if no track within the attempts could wind its full length without
    /// coming too close to itself; the longest one is returned instead.</param>
    public static Vector2[] Generate(int seed, Settings settings, out bool meetsSettings) =>
        Generate(seed, settings, out meetsSettings, out _);

    /// <inheritdoc cref="Generate(int, Settings, out bool)"/>
    /// <param name="shape">What the track returned is like to drive.</param>
    public static Vector2[] Generate(int seed, Settings settings, out bool meetsSettings, out Shape shape)
    {
        Random random = new Random(seed);

        Vector2[] best = null;
        float bestBalance = float.MinValue;
        shape = default;

        // The furthest any track got, in case none get their full length
        List<Vector2> furthest = null;

        for (int attempt = 0; attempt < Mathf.Max(1, settings.MaxAttempts); attempt++)
        {
            List<Vector2> course = Build(random, settings, out bool finished);

            if (finished == false)
            {
                if (furthest == null || course.Count > furthest.Count)
                    furthest = course;

                continue;
            }

            Vector2[] track = Resample(course, settings.Spacing);
            Shape trackShape = Measure(track, settings);
            float balance = Balance(trackShape, settings);

            if (balance > bestBalance)
            {
                best = track;
                bestBalance = balance;
                shape = trackShape;
            }

            if (balance >= 1f)
                break;
        }

        meetsSettings = best != null;

        if (best == null)
        {
            best = Resample(furthest, settings.Spacing);
            shape = Measure(best, settings);
        }

        return best;
    }

    #region Building

    /// <summary>A track as it's built, piece by piece.</summary>
    private class Course
    {
        public readonly List<Vector2> Points = new List<Vector2>();

        /// <summary>Distance along the track to each point.</summary>
        public readonly List<float> Distances = new List<float>();

        public Vector2 Heading;
        public float LeftTurning;
        public float RightTurning;

        public Vector2 End => Points[^1];
        public float Length => Distances[^1];
    }

    /// <summary>A corner then a straight, as points following on from the end of a course.</summary>
    private class Piece
    {
        public readonly List<Vector2> Points = new List<Vector2>();

        /// <summary>Distance along the track from the end of the course to each point.</summary>
        public readonly List<float> Distances = new List<float>();

        public float Turn;
        public Vector2 Heading;
    }

    /// <summary>The corners that fit at one point of a track, best first, and how the track was before them.</summary>
    private class Step
    {
        public List<Piece> Candidates;
        public int Next;

        public int PointCount;
        public Vector2 Heading;
        public float LeftTurning;
        public float RightTurning;
    }

    /// <summary>One go at a track: a straight to start, then corners and straights until it's long enough.</summary>
    /// <param name="finished">False if it ran out of room before it was long enough.</param>
    private static List<Vector2> Build(Random random, Settings settings, out bool finished)
    {
        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        Vector2 halfArea = settings.Area / 2f;
        float targetLength = Range(settings.Length.x, settings.Length.y);
        float endStraight = Mathf.Max(settings.EndStraight, settings.Spacing);

        // Start near one side of the area, running along it, so the track has the rest of the area to wind about
        Course course = new Course();
        float margin = Mathf.Min(1.5f, Mathf.Min(halfArea.x, halfArea.y) / 2f);
        Vector2 inner = halfArea - Vector2.one * margin;
        bool alongX = random.NextDouble() < 0.5;
        float side = random.NextDouble() < 0.5 ? -1f : 1f;
        float direction = random.NextDouble() < 0.5 ? -1f : 1f;

        Vector2 start = alongX
            ? new Vector2(Range(-inner.x, inner.x) * 0.5f - direction * inner.x * 0.5f, side * inner.y)
            : new Vector2(side * inner.x, Range(-inner.y, inner.y) * 0.5f - direction * inner.y * 0.5f);

        course.Points.Add(start);
        course.Distances.Add(0f);
        course.Heading = alongX ? new Vector2(direction, 0f) : new Vector2(0f, direction);

        float firstStraight = Range(endStraight, Mathf.Max(endStraight, settings.StraightLengths.y));
        Piece first = MakePiece(course, 0f, 0f, firstStraight, settings.Spacing);

        if (Clash(course, first.Points, first.Distances, settings) < first.Points.Count)
        {
            finished = false;
            return course.Points;
        }

        Append(course, first);

        Stack<Step> steps = new Stack<Step>();
        int placements = 0;

        while (course.Length < targetLength)
        {
            steps.Push(new Step
            {
                Candidates = Candidates(course, random, settings, targetLength),
                PointCount = course.Points.Count,
                Heading = course.Heading,
                LeftTurning = course.LeftTurning,
                RightTurning = course.RightTurning,
            });

            // Lay the best corner left here, taking up the last ones laid when there's none
            while (true)
            {
                Step step = steps.Peek();

                if (step.Next < step.Candidates.Count && ++placements <= MaxPlacements)
                {
                    Append(course, step.Candidates[step.Next++]);
                    break;
                }

                steps.Pop();

                if (steps.Count == 0 || placements > MaxPlacements)
                {
                    finished = false;
                    return course.Points;
                }

                TakeUpTo(course, steps.Peek());
            }
        }

        finished = true;
        return course.Points;
    }

    /// <summary>
    /// Random corners, each with a straight after, that fit on the end of the course, best first: those that leave
    /// room ahead and even out the turning left and right.
    /// </summary>
    private static List<Piece> Candidates(Course course, Random random, Settings settings, float targetLength)
    {
        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        float endStraight = Mathf.Max(settings.EndStraight, settings.Spacing);
        float lean = course.LeftTurning - course.RightTurning;

        List<Piece> candidates = new List<Piece>(CandidatesPerCorner);
        List<float> rankings = new List<float>(CandidatesPerCorner);

        for (int candidate = 0; candidate < CandidatesPerCorner; candidate++)
        {
            // Try the way that's turned less so far more often
            bool left = random.NextDouble() < Mathf.Clamp01(0.5f - lean / (2f * Mathf.PI));

            float turn = Range(settings.CornerAngles.x, settings.CornerAngles.y) * Mathf.Deg2Rad * (left ? 1f : -1f);
            float radius = Range(settings.CornerRadii.x, settings.CornerRadii.y);
            float straight = Range(settings.StraightLengths.x, settings.StraightLengths.y);

            // The last straight is long enough for the finish line
            if (course.Length + Mathf.Abs(turn) * radius + straight >= targetLength)
                straight = Mathf.Max(straight, endStraight);

            Piece piece = MakePiece(course, turn, radius, straight, settings.Spacing);

            if (Clash(course, piece.Points, piece.Distances, settings) < piece.Points.Count)
                continue;

            float ranking = Mathf.Min(Openness(course, piece, settings), EnoughRoom) + Range(0f, RankingJitter);

            if (Mathf.Abs(lean + turn) < Mathf.Abs(lean))
                ranking += EvenTurningBonus;

            int index = 0;
            while (index < rankings.Count && rankings[index] >= ranking)
                index++;

            candidates.Insert(index, piece);
            rankings.Insert(index, ranking);
        }

        return candidates;
    }

    /// <summary>Take up the pieces laid since the step, back to how the course was then.</summary>
    private static void TakeUpTo(Course course, Step step)
    {
        int removed = course.Points.Count - step.PointCount;

        course.Points.RemoveRange(step.PointCount, removed);
        course.Distances.RemoveRange(step.PointCount, removed);
        course.Heading = step.Heading;
        course.LeftTurning = step.LeftTurning;
        course.RightTurning = step.RightTurning;
    }

    /// <summary>A corner of the given turn and radius, then a straight, from the end of the course.</summary>
    private static Piece MakePiece(Course course, float turn, float radius, float straight, float spacing)
    {
        Piece piece = new Piece { Turn = turn };
        Vector2 heading = course.Heading;
        Vector2 position = course.End;
        float distance = 0f;

        if (Mathf.Abs(turn) > 0f && radius > 0f)
        {
            // Round a centre to the inside of the corner
            Vector2 inside = turn > 0f ? new Vector2(-heading.y, heading.x) : new Vector2(heading.y, -heading.x);
            Vector2 centre = position + inside * radius;
            Vector2 fromCentre = position - centre;

            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(turn) * radius / spacing));
            float step = Mathf.Abs(turn) * radius / steps;

            for (int i = 1; i <= steps; i++)
            {
                distance += step;
                piece.Points.Add(centre + Rotate(fromCentre, turn * i / steps));
                piece.Distances.Add(distance);
            }

            heading = Rotate(heading, turn);
            position = piece.Points[^1];
        }

        int straightSteps = Mathf.Max(1, Mathf.CeilToInt(straight / spacing));

        for (int i = 1; i <= straightSteps; i++)
        {
            piece.Points.Add(position + heading * (straight * i / straightSteps));
            piece.Distances.Add(distance + straight * i / straightSteps);
        }

        piece.Heading = heading;
        return piece;
    }

    private static void Append(Course course, Piece piece)
    {
        float length = course.Length;

        course.Points.AddRange(piece.Points);

        foreach (float distance in piece.Distances)
            course.Distances.Add(length + distance);

        course.Heading = piece.Heading;

        if (piece.Turn > 0f)
            course.LeftTurning += piece.Turn;
        else
            course.RightTurning -= piece.Turn;
    }

    /// <summary>
    /// The first of some points following on from the end of the course that's outside the area or too close to
    /// an earlier stretch of the course, or the number of points if none are. Points of the course less than a
    /// quarter turn of the clearance back along the track count as the same stretch.
    /// </summary>
    /// <param name="distances">Distance along the track from the end of the course to each point.</param>
    private static int Clash(Course course, List<Vector2> points, List<float> distances, Settings settings)
    {
        Vector2 halfArea = settings.Area / 2f;
        float clearanceSqr = settings.MinClearance * settings.MinClearance;
        float sameStretch = settings.MinClearance * Mathf.PI / 2f;

        for (int p = 0; p < points.Count; p++)
        {
            Vector2 point = points[p];

            if (Mathf.Abs(point.x) > halfArea.x || Mathf.Abs(point.y) > halfArea.y)
                return p;

            // Every other point of the course is close enough, at a fraction of the clearance apart
            for (int i = 0; i < course.Points.Count; i += 2)
            {
                if (course.Length - course.Distances[i] + distances[p] < sameStretch)
                    break;

                if ((course.Points[i] - point).sqrMagnitude < clearanceSqr)
                    return p;
            }
        }

        return points.Count;
    }

    /// <summary>How far the track could run straight on after the piece before it ran out of room.</summary>
    private static float Openness(Course course, Piece piece, Settings settings)
    {
        List<Vector2> ahead = new List<Vector2>();
        List<float> distances = new List<float>();
        Vector2 end = piece.Points[^1];
        float pieceLength = piece.Distances[^1];

        for (float distance = LookAheadStep; distance <= LookAhead; distance += LookAheadStep)
        {
            ahead.Add(end + piece.Heading * distance);
            distances.Add(pieceLength + distance);
        }

        return Clash(course, ahead, distances, settings) * LookAheadStep;
    }

    private static Vector2 Rotate(Vector2 vector, float radians)
    {
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);

        return new Vector2(vector.x * cos - vector.y * sin, vector.x * sin + vector.y * cos);
    }

    /// <summary>Points the given distance apart along a line, as near as a whole number of them allows.</summary>
    private static Vector2[] Resample(List<Vector2> points, float spacing)
    {
        int count = points.Count;

        if (count < 2)
            return points.ToArray();

        float[] distances = new float[count];

        for (int i = 1; i < count; i++)
            distances[i] = distances[i - 1] + Vector2.Distance(points[i - 1], points[i]);

        float length = distances[count - 1];
        int segments = Mathf.Max(1, Mathf.RoundToInt(length / Mathf.Max(spacing, 0.01f)));
        float step = length / segments;

        Vector2[] resampled = new Vector2[segments + 1];
        int segment = 0;

        for (int i = 0; i <= segments; i++)
        {
            float distance = i * step;

            while (segment < count - 2 && distances[segment + 1] < distance)
                segment++;

            float segmentLength = distances[segment + 1] - distances[segment];
            float t = segmentLength > 0f ? Mathf.Clamp01((distance - distances[segment]) / segmentLength) : 0f;

            resampled[i] = Vector2.Lerp(points[segment], points[segment + 1], t);
        }

        return resampled;
    }

    #endregion

    #region Measuring

    /// <summary>What a track is like to drive.</summary>
    public static Shape Measure(Vector2[] track, Settings settings)
    {
        int count = track.Length;
        float spacing = settings.Spacing;
        float[] radii = CornerRadii(track, Mathf.Max(1, Mathf.RoundToInt(0.5f / spacing)));

        Shape shape = default;

        for (int i = 1; i < count - 1; i++)
        {
            float turn = Vector2.SignedAngle(track[i] - track[i - 1], track[i + 1] - track[i]);

            if (turn > 0f)
                shape.LeftTurning += turn;
            else
                shape.RightTurning -= turn;

            if (radii[i] < settings.TightRadius)
                shape.TightTurning += Mathf.Abs(turn);
        }

        for (int i = 1; i < count; i++)
            shape.Length += Vector2.Distance(track[i - 1], track[i]);

        int longest = 0;
        int run = 0;

        foreach (float radius in radii)
        {
            run = radius >= StraightRadius ? run + 1 : 0;
            longest = Mathf.Max(longest, run);
        }

        shape.LongestStraight = longest * spacing;

        return shape;
    }

    /// <summary>How near a track is to the balance looked for: the worst of its parts, as a fraction of what's
    /// looked for. 1 has it all.</summary>
    private static float Balance(Shape shape, Settings settings)
    {
        float Part(float value, float target) => target > 0f ? Mathf.Min(1f, value / target) : 1f;

        float turning = shape.LeftTurning + shape.RightTurning;
        float leastTurning = Mathf.Min(shape.LeftTurning, shape.RightTurning);

        return Mathf.Min(
            Part(shape.LongestStraight, settings.LongestStraight),
            Mathf.Min(Part(shape.TightTurning, settings.TightTurning), Part(leastTurning, settings.TurnBalance * turning)));
    }

    /// <summary>Radius of the circle through each point and the points about half a unit either side of it.</summary>
    private static float[] CornerRadii(Vector2[] track, int reach)
    {
        int count = track.Length;
        float[] radii = new float[count];

        for (int i = 0; i < count; i++)
        {
            Vector2 a = track[Mathf.Max(0, i - reach)];
            Vector2 b = track[i];
            Vector2 c = track[Mathf.Min(count - 1, i + reach)];

            float doubleArea = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));

            radii[i] = doubleArea < 1e-6f
                ? float.PositiveInfinity
                : Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(c, a) / (2f * doubleArea);
        }

        return radii;
    }

    #endregion
}
