using GoodHub.Core.Runtime;
using UnityEngine;

/// <summary>The track the cars train on, and a new random one each time training moves on.</summary>
public class TrackManager : SceneSingleton<TrackManager>
{
    [SerializeField] private TrackCircuit _track;

    public TrackCircuit CurrentTrack => _track;

    /// <summary>Replace the current track with a new random one.</summary>
    public void GenerateNextTrack()
    {
        _track.GenerateNextTrack();
    }
}
