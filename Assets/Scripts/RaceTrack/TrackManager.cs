using GoodHub.Core.Runtime;
using UnityEngine;

/// <summary>
/// The track the cars drive on. The first is made from the simulation's seed, on the car trainer, so the same seed
/// always starts on the same track; each time training moves on, the next seed makes a new one.
/// </summary>
public class TrackManager : SceneSingleton<TrackManager>
{
    [SerializeField] private TrackCircuit _track;

    public TrackCircuit CurrentTrack => _track;

    private void Awake()
    {
        // Before anything drives on it, the trainer's cars or a car driving on its own
        _track.GenerateTrack(FirstTrackSeed());
    }

    /// <summary>Replace the current track with a new random one.</summary>
    public void GenerateNextTrack()
    {
        _track.GenerateNextTrack();
    }

    /// <summary>
    /// The seed the first track is made from: the simulation's seed, on the car trainer, even with the trainer
    /// turned off. 0 if there's no trainer.
    /// </summary>
    public static int FirstTrackSeed()
    {
        CarAgentTrainer trainer = FindFirstObjectByType<CarAgentTrainer>(FindObjectsInactive.Include);

        return trainer != null ? trainer.Seed : 0;
    }
}
