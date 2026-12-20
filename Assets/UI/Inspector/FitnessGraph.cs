using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A line chart of the best fitness in each generation, drawn as a single mesh: flat grid lines, a sharp line, a faint
/// fill under it and a square on the latest value. The y axis starts at 0 and rounds up to a tidy number.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class FitnessGraph : MaskableGraphic
{
    [SerializeField] private Color _lineColour = new Color(0.25f, 0.72f, 0.96f);
    [SerializeField] private Color _fillColour = new Color(0.25f, 0.72f, 0.96f, 0.1f);
    [SerializeField] private Color _gridColour = new Color(1f, 1f, 1f, 0.06f);
    [SerializeField] private float _lineWidth = 2f;
    [SerializeField] private float _markerSize = 6f;
    [SerializeField] private int _gridDivisions = 4;

    [Header("Labels")]
    [SerializeField] private TMP_Text _yMaxLabel;
    [SerializeField] private TMP_Text _yMidLabel;
    [SerializeField] private TMP_Text _yMinLabel;
    [SerializeField] private TMP_Text _xMinLabel;
    [SerializeField] private TMP_Text _xMaxLabel;
    [Tooltip("Shown until there are two generations to draw a line between")]
    [SerializeField] private TMP_Text _emptyLabel;

    private readonly List<Vector2> _points = new List<Vector2>();
    private float _xMin;
    private float _xMax = 1f;
    private float _yMax = 1f;

    public void SetData(IReadOnlyList<Vector2> points)
    {
        _points.Clear();

        float highest = 0f;

        for (int i = 0; i < points.Count; i++)
        {
            _points.Add(points[i]);
            highest = Mathf.Max(highest, points[i].y);
        }

        _xMin = _points.Count > 0 ? _points[0].x : 0f;
        _xMax = _points.Count > 1 ? _points[_points.Count - 1].x : _xMin + 1f;
        _yMax = NiceCeiling(highest);

        SetLabel(_yMaxLabel, FormatValue(_yMax));
        SetLabel(_yMidLabel, FormatValue(_yMax / 2f));
        SetLabel(_yMinLabel, "0");
        SetLabel(_xMinLabel, _xMin.ToString("0"));
        SetLabel(_xMaxLabel, _xMax.ToString("0"));

        if (_emptyLabel != null)
            _emptyLabel.gameObject.SetActive(_points.Count < 2);

        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = GetPixelAdjustedRect();

        for (int i = 0; i <= _gridDivisions; i++)
        {
            float y = rect.yMin + rect.height * i / Mathf.Max(1, _gridDivisions);
            AddQuad(vh, new Vector2(rect.xMin, y - 0.5f), new Vector2(rect.xMin, y + 0.5f), new Vector2(rect.xMax, y + 0.5f), new Vector2(rect.xMax, y - 0.5f), _gridColour);
        }

        if (_points.Count < 2)
            return;

        Vector2 previous = ToGraph(_points[0], rect);

        for (int i = 1; i < _points.Count; i++)
        {
            Vector2 current = ToGraph(_points[i], rect);

            AddQuad(vh, new Vector2(previous.x, rect.yMin), previous, current, new Vector2(current.x, rect.yMin), _fillColour);
            AddLine(vh, previous, current);

            previous = current;
        }

        Vector2 half = Vector2.one * (_markerSize / 2f);
        AddQuad(vh, previous - half, new Vector2(previous.x - half.x, previous.y + half.y), previous + half, new Vector2(previous.x + half.x, previous.y - half.y), _lineColour);
    }

    private Vector2 ToGraph(Vector2 point, Rect rect)
    {
        float x = Mathf.InverseLerp(_xMin, _xMax, point.x);
        float y = Mathf.Clamp01(point.y / _yMax);

        return new Vector2(rect.xMin + x * rect.width, rect.yMin + y * rect.height);
    }

    private void AddLine(VertexHelper vh, Vector2 from, Vector2 to)
    {
        Vector2 direction = (to - from).normalized;
        Vector2 normal = new Vector2(-direction.y, direction.x) * (_lineWidth / 2f);

        AddQuad(vh, from - normal, from + normal, to + normal, to - normal, _lineColour);
    }

    private void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color quadColour)
    {
        Color32 tinted = quadColour * color;
        int start = vh.currentVertCount;

        vh.AddVert(a, tinted, Vector4.zero);
        vh.AddVert(b, tinted, Vector4.zero);
        vh.AddVert(c, tinted, Vector4.zero);
        vh.AddVert(d, tinted, Vector4.zero);

        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start + 2, start + 3, start);
    }

    /// <summary>The next 1, 2, 2.5 or 5 times a power of ten at or above the value, so the axis has round numbers.</summary>
    private static float NiceCeiling(float value)
    {
        if (value <= 0f)
            return 1f;

        float magnitude = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(value)));
        float fraction = value / magnitude;

        float nice = fraction <= 1f ? 1f : fraction <= 2f ? 2f : fraction <= 2.5f ? 2.5f : fraction <= 5f ? 5f : 10f;

        return nice * magnitude;
    }

    private static string FormatValue(float value) => value.ToString(Mathf.Approximately(value % 1f, 0f) ? "0" : "0.#");

    private static void SetLabel(TMP_Text label, string text)
    {
        if (label != null)
            label.text = text;
    }
}
