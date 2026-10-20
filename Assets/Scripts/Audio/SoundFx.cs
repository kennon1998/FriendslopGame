using System.Collections.Generic;
using UnityEngine;
using Friendslop.Game;

namespace Friendslop.Audio
{
    public enum Sound
    {
        Grab,           // you picked up an orb
        HitWarning,     // someone else's orb just hit you
        BlurBomb,
        SlowTrap,
        BigDig,
        ScreenShake,
        ReverseControls,
        IceFloor,
        SpeedBoost,
        OrbSpawn,
        OrbVanish,
        BlockBreak,
        DigSwing,
        CountdownBeep,
        CountdownGo,
        RoundWin,
    }

    // Every sound in the game, synthesized at startup (no audio files to import or license).
    // Play2D for things that happen to *you*; PlayAt for things in the world (positional).
    public class SoundFx : MonoBehaviour
    {
        const int Rate = 44100;
        const int PoolSize = 20;

        [Range(0f, 1f)] public float masterVolume = 0.7f;

        private static SoundFx instance;
        private readonly Dictionary<Sound, AudioClip> clips = new();
        private readonly List<AudioSource> pool = new();
        private int next;

        private static SoundFx Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("SoundFx");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<SoundFx>();
                }
                return instance;
            }
        }

        public static void Play2D(Sound sound, float volume = 1f, float pitch = 1f) =>
            Instance.PlayInternal(sound, null, volume, pitch);

        public static void PlayAt(Sound sound, Vector3 position, float volume = 1f, float pitch = 1f) =>
            Instance.PlayInternal(sound, position, volume, pitch);

        // The sound for a power-up's effect landing on someone
        public static Sound ForPowerUp(PowerUpType type) => type switch
        {
            PowerUpType.BlurBomb => Sound.BlurBomb,
            PowerUpType.SlowTrap => Sound.SlowTrap,
            PowerUpType.BigDig => Sound.BigDig,
            PowerUpType.ScreenShake => Sound.ScreenShake,
            PowerUpType.ReverseControls => Sound.ReverseControls,
            PowerUpType.IceFloor => Sound.IceFloor,
            PowerUpType.SpeedBoost => Sound.SpeedBoost,
            _ => Sound.Grab,
        };

        private void Awake()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                var child = new GameObject($"Voice{i}");
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 2f;
                src.maxDistance = 35f;
                pool.Add(src);
            }
        }

        private void PlayInternal(Sound sound, Vector3? position, float volume, float pitch)
        {
            // Reuse a free voice; if all are busy (e.g. Big Dig breaking 25 blocks), steal the oldest
            AudioSource src = null;
            for (int i = 0; i < pool.Count; i++)
            {
                var candidate = pool[(next + i) % pool.Count];
                if (!candidate.isPlaying) { src = candidate; next = (next + i + 1) % pool.Count; break; }
            }
            if (src == null) { src = pool[next]; next = (next + 1) % pool.Count; }

            src.clip = GetClip(sound);
            src.volume = Mathf.Clamp01(volume * masterVolume * GameSettings.EffectsVolume);
            src.pitch = pitch;
            if (position.HasValue)
            {
                src.spatialBlend = 1f;
                src.transform.position = position.Value;
            }
            else
            {
                src.spatialBlend = 0f;
            }
            src.Play();
        }

        private AudioClip GetClip(Sound sound)
        {
            if (!clips.TryGetValue(sound, out var clip))
            {
                var data = Synthesize(sound);
                clip = AudioClip.Create(sound.ToString(), data.Length, 1, Rate, false);
                clip.SetData(data, 0);
                clips[sound] = clip;
            }
            return clip;
        }

        // ===================== Synthesis =====================

        private static float[] Synthesize(Sound sound)
        {
            switch (sound)
            {
                case Sound.Grab: // bright rising arpeggio
                    return Mix(Note(784f, 0.12f, 0f), Note(988f, 0.12f, 0.08f), Note(1319f, 0.25f, 0.16f));

                case Sound.HitWarning: // two-tone alarm, falling
                    return Mix(Tone(880f, 880f, 0.14f, Wave.Square, 0.25f), Delay(Tone(587f, 587f, 0.2f, Wave.Square, 0.25f), 0.15f));

                case Sound.BlurBomb: // deep muffled whoosh
                    return Mix(Noise(0.9f, 0.5f, lowpass: 0.04f, attack: 0.25f), Tone(220f, 90f, 0.9f, Wave.Sine, 0.35f));

                case Sound.SlowTrap: // muddy squelch: wobbling low tone through noise
                    return Mix(Tone(110f, 55f, 0.6f, Wave.Sine, 0.7f, vibratoHz: 9f, vibratoDepth: 0.15f), Noise(0.45f, 0.25f, lowpass: 0.08f));

                case Sound.BigDig: // power-up sweep upward
                    return Mix(Tone(200f, 900f, 0.55f, Wave.Square, 0.25f), Tone(400f, 1800f, 0.55f, Wave.Sine, 0.2f));

                case Sound.ScreenShake: // long rumble with tremolo
                    return Tremolo(Mix(Noise(2.6f, 0.7f, lowpass: 0.02f, attack: 0.05f), Tone(55f, 40f, 2.6f, Wave.Sine, 0.5f)), 11f);

                case Sound.ReverseControls: // seasick warble
                    return Tone(500f, 500f, 0.7f, Wave.Triangle, 0.4f, vibratoHz: 7f, vibratoDepth: 0.35f);

                case Sound.IceFloor: // glassy shimmer
                    return Mix(Note(2093f, 0.6f, 0f, 0.25f), Note(2637f, 0.55f, 0.06f, 0.2f), Note(3136f, 0.5f, 0.12f, 0.18f), Note(3951f, 0.45f, 0.18f, 0.15f));

                case Sound.SpeedBoost: // quick zip upward
                    return Tone(300f, 1600f, 0.3f, Wave.Saw, 0.25f);

                case Sound.OrbSpawn: // soft ping
                    return Note(1175f, 0.35f, 0f, 0.35f);

                case Sound.OrbVanish: // little pop down
                    return Tone(700f, 180f, 0.14f, Wave.Sine, 0.45f);

                case Sound.BlockBreak: // crunchy burst
                    return Mix(Noise(0.2f, 0.6f, lowpass: 0.25f), Tone(140f, 60f, 0.15f, Wave.Square, 0.25f));

                case Sound.DigSwing: // short airy whoosh
                    return Noise(0.12f, 0.35f, lowpass: 0.15f, attack: 0.4f);

                case Sound.CountdownBeep:
                    return Tone(660f, 660f, 0.15f, Wave.Square, 0.25f);

                case Sound.CountdownGo:
                    return Mix(Tone(990f, 990f, 0.35f, Wave.Square, 0.25f), Tone(1320f, 1320f, 0.35f, Wave.Sine, 0.2f));

                case Sound.RoundWin: // little fanfare
                    return Mix(Note(523f, 0.15f, 0f), Note(659f, 0.15f, 0.12f), Note(784f, 0.15f, 0.24f), Note(1047f, 0.45f, 0.36f));
            }
            return new float[Rate / 10];
        }

        private enum Wave { Sine, Square, Saw, Triangle }

        // Frequency sweep from f0 to f1 with a quick attack and exponential-ish decay
        private static float[] Tone(float f0, float f1, float seconds, Wave wave, float gain,
            float vibratoHz = 0f, float vibratoDepth = 0f)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float f = Mathf.Lerp(f0, f1, t);
                if (vibratoHz > 0f) f *= 1f + Mathf.Sin(2f * Mathf.PI * vibratoHz * i / Rate) * vibratoDepth;
                phase += f / Rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float s = wave switch
                {
                    Wave.Square => p < 0.5f ? 1f : -1f,
                    Wave.Saw => 2f * p - 1f,
                    Wave.Triangle => 1f - 4f * Mathf.Abs(p - 0.5f),
                    _ => Mathf.Sin(2f * Mathf.PI * p),
                };
                data[i] = s * Envelope(t, 0.02f) * gain;
            }
            return data;
        }

        // A plucked bell-like note (fundamental + octave) starting after `start` seconds
        private static float[] Note(float freq, float seconds, float start, float gain = 0.35f)
        {
            int offset = (int)(start * Rate);
            int n = (int)(seconds * Rate);
            var data = new float[offset + n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 9f) * Mathf.Min(1f, t * 400f);
                data[offset + i] = (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.35f * Mathf.Sin(4f * Mathf.PI * freq * t)) * env * gain;
            }
            return data;
        }

        // Filtered noise; lower `lowpass` = darker (0..1)
        private static float[] Noise(float seconds, float gain, float lowpass = 1f, float attack = 0.01f)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            var rng = new System.Random(n);
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                y += (white - y) * lowpass;
                data[i] = y * Envelope(t, attack) * gain * (lowpass < 0.2f ? 3f : 1f);
            }
            return data;
        }

        private static float[] Delay(float[] src, float seconds)
        {
            int offset = (int)(seconds * Rate);
            var data = new float[src.Length + offset];
            System.Array.Copy(src, 0, data, offset, src.Length);
            return data;
        }

        private static float[] Tremolo(float[] src, float hz)
        {
            for (int i = 0; i < src.Length; i++)
                src[i] *= 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * hz * i / Rate);
            return src;
        }

        private static float[] Mix(params float[][] layers)
        {
            int n = 0;
            foreach (var l in layers) n = Mathf.Max(n, l.Length);
            var data = new float[n];
            foreach (var l in layers)
                for (int i = 0; i < l.Length; i++) data[i] += l[i];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            return data;
        }

        // Attack (fraction of the length) then a smooth fade to zero
        private static float Envelope(float t, float attack)
        {
            if (t < attack) return t / Mathf.Max(0.0001f, attack);
            float d = (t - attack) / Mathf.Max(0.0001f, 1f - attack);
            return (1f - d) * (1f - d);
        }
    }
}
