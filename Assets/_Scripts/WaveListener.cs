using System.Collections;
using UnityEngine;

/// <summary>
/// Optional hook for the GameDirector: a level can add one of these to run its own show around the waves
/// (e.g. the UFO level). Levels without one are not affected.
/// </summary>
public abstract class WaveListener : MonoBehaviour
{
    /// <summary>Before the first wave.</summary>
    public virtual IEnumerator OnLevelStart() { yield break; }

    /// <summary>After the wave banner, right before the chains are spawned.</summary>
    public virtual IEnumerator OnWaveStart(int wave, int waveCount, TargetManagement[] paths) { yield break; }

    /// <summary>When every chain of the wave is gone.</summary>
    public virtual IEnumerator OnWaveCleared(int wave, int waveCount, TargetManagement[] paths) { yield break; }

    public virtual void OnGameOver() { }
}
