using UnityEngine;

/// <summary>
/// Zooms and pans the camera over the race track: scroll to zoom in or out on the place under the mouse, and drag
/// with any mouse button to pan. Zoomed all the way out it shows the whole track, whichever track that is and whatever
/// shape the window is, and it never looks past the ground shown then.
/// </summary>
[RequireComponent(typeof(Camera))]
public class TrackCamera : MonoBehaviour
{
    [Tooltip("Least ground shown round the track when zoomed all the way out")]
    [SerializeField] private float _margin = 1f;
    [Tooltip("Height of the ground in view when zoomed all the way in")]
    [SerializeField] private float _closestHeight = 4f;
    [Tooltip("How many times closer one notch of the scroll wheel zooms in")]
    [SerializeField] private float _zoomPerNotch = 1.1f;

    private Camera _camera;

    // How many times closer the view is than the one of the whole track, and the place in the middle of it
    private float _zoom = 1f;
    private Vector2 _centre;

    // The place on the ground that was under the mouse when it started dragging, kept under it until it's let go
    private bool _isDragging;
    private Vector2 _grabbedPlace;

    private void Awake()
    {
        _camera = GetComponent<Camera>();
    }

    private void LateUpdate()
    {
        // The camera only covers the part of the screen beside the inspector, so the mouse is ignored over that
        Vector2 mouse = Input.mousePosition;
        bool isMouseOverView = _camera.pixelRect.Contains(mouse);

        if (isMouseOverView && Input.mouseScrollDelta.y != 0f)
            ZoomAt(mouse, Mathf.Pow(_zoomPerNotch, Input.mouseScrollDelta.y));

        bool isButtonHeld = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
        bool isButtonPressed = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);

        if (isButtonPressed && isMouseOverView)
        {
            _isDragging = true;
            _grabbedPlace = PlaceAt(mouse);
        }
        else if (isButtonHeld == false)
        {
            _isDragging = false;
        }

        if (_isDragging)
            _centre += _grabbedPlace - PlaceAt(mouse);

        // Every frame, as a new track or a change of the window's shape changes what the whole track takes to show
        KeepInFrame();

        _camera.orthographicSize = FrameExtents().y / _zoom;
        transform.position = new Vector3(_centre.x, _centre.y, transform.position.z);
    }

    /// <summary>Zoom in by a multiple, or out by one below 1, keeping the place under a point of the screen there.</summary>
    private void ZoomAt(Vector2 screenPoint, float multiple)
    {
        Vector2 place = PlaceAt(screenPoint);

        _zoom *= multiple;
        KeepInFrame();

        _centre += place - PlaceAt(screenPoint);
    }

    /// <summary>The place on the ground under a point of the screen.</summary>
    private Vector2 PlaceAt(Vector2 screenPoint)
    {
        Rect view = _camera.pixelRect;
        float unitsPerPixel = 2f * FrameExtents().y / _zoom / view.height;

        return _centre + (screenPoint - view.center) * unitsPerPixel;
    }

    /// <summary>Limit the zoom to between the whole track and the closest view, and the view to the frame.</summary>
    private void KeepInFrame()
    {
        Vector2 frameExtents = FrameExtents();
        Vector2 frameCentre = Track.Bounds.center;

        _zoom = Mathf.Clamp(_zoom, 1f, Mathf.Max(1f, 2f * frameExtents.y / _closestHeight));

        Vector2 furthest = frameExtents - frameExtents / _zoom;
        Vector2 offset = _centre - frameCentre;

        _centre = frameCentre + new Vector2(
            Mathf.Clamp(offset.x, -furthest.x, furthest.x),
            Mathf.Clamp(offset.y, -furthest.y, furthest.y));
    }

    /// <summary>Half the size of the frame: the smallest view of the camera's shape that has the whole track in it.</summary>
    private Vector2 FrameExtents()
    {
        Vector2 extents = (Vector2)Track.Bounds.extents + Vector2.one * _margin;
        float height = Mathf.Max(extents.y, extents.x / _camera.aspect);

        return new Vector2(height * _camera.aspect, height);
    }

    private static TrackCircuit Track => TrackManager.Singleton.CurrentTrack;
}
