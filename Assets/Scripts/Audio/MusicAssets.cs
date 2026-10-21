using UnityEngine;

namespace Friendslop.Audio
{
    // Links to downloaded music (the Battle Music Pack), so MusicPlayer can load it at runtime
    // and builds include it. Filled in by Editor/MusicAssetsSetup; when it's missing or empty the
    // procedural chiptune plays during rounds.
    public class MusicAssets : ScriptableObject
    {
        public const string AssetName = "MusicAssets";

        [Tooltip("Played during rounds: a random one each round, the next when one finishes")]
        public AudioClip[] battleTracks = new AudioClip[0];

        public bool HasBattle
        {
            get
            {
                foreach (var clip in battleTracks) if (clip != null) return true;
                return false;
            }
        }
    }
}
