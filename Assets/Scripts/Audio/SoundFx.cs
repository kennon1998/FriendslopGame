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
        Bat,            // you got the bat
        BatHit,         // someone got launched (positional)
        SuperJump,
        LongShovel,
        OrbSpawn,
        OrbVanish,
        BlockBreak,
        DigSwing,
        CountdownBeep,
        CountdownGo,
        RoundWin,
        CoinPickup,     // classic two-note ding
        CoinLost,       // a coin fell with its block
        CoinBonus,      // catch-up coins after being knocked out
        ShopBuy,
        ShopDenied,
        Woof,           // the shopkeeper
        Earthquake,
        DirtToss,
        DirtSplat,
        IcePatch,
        GhostStep,
        Footstep,           // soft thud per step (MovementSounds)
        LandingThud,        // landing on a block after a jump or drop
        EliminationFall,    // falling out of the arena: descending whoop
        FireWarn,           // Hellfire: jets about to fire (hiss)
        FireJet,            // Hellfire: roaring flames
        LavaWarn,           // Hellfire: a block about to erupt (rumble)
        LavaErupt,          // Hellfire: eruption
        Ignite,             // caught fire
        Meow,               // a cat's "mee-ow" (pitch varies by cat color)
        Yowl,               // holding meow: a long, wavering angry yowl
        Swap,               // Swap orb: a poof
        FuseHiss,           // Hot Potato: the fuse is burning
        PotatoBoom,         // Hot Potato: kaboom
        Boo,                // a ghost cat cracks a block
        GorillaGrunt,       // Gorilla boss's "meow": a deep "hoo-hoo"
        GorillaRoar,        // Gorilla boss's "yowl": chest beat, then a roar
        CheetahChirp,       // Cheetah boss's "meow": cheetahs chirp like birds
        CheetahSnarl,       // Cheetah boss's "yowl": a hiss into a growl
        Pounce,             // Cheetah's light, quick footfall
        // Loops, played by MusicPlayer (not through Play2D / PlayAt)
        Ambient,            // low wind and hum during rounds
        BackgroundGameplay, // upbeat chiptune
        BackgroundShop,     // calm loop for the lobby and the shop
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

        private void OnDestroy()
        {
            if (instance == this) instance = null;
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
            PowerUpType.Bat => Sound.Bat,
            PowerUpType.SuperJump => Sound.SuperJump,
            PowerUpType.LongShovel => Sound.LongShovel,
            PowerUpType.Swap => Sound.Swap,
            PowerUpType.HotPotato => Sound.FuseHiss,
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

        // A burst of the same sound (Big Dig breaking 25 blocks at once) stacks into one loud,
        // crackly clip; past a few copies in the same instant the extras add nothing but distortion
        const int MaxSameSoundPerBurst = 3;
        const float BurstWindow = 0.05f;
        private readonly Dictionary<Sound, float> burstStart = new();
        private readonly Dictionary<Sound, int> burstCount = new();

        private bool TooManyAtOnce(Sound sound)
        {
            float now = Time.unscaledTime;
            if (!burstStart.TryGetValue(sound, out float start) || now - start > BurstWindow)
            {
                burstStart[sound] = now;
                burstCount[sound] = 1;
                return false;
            }
            burstCount[sound]++;
            return burstCount[sound] > MaxSameSoundPerBurst;
        }

        // Any mix of sounds piling into the same instant (a long frame hitch, like the shop room
        // being built, releases everything queued during it at once) is capped too, so it can't
        // stack into one loud, jammed burst. The first few still play.
        const int MaxNewVoicesPerBurst = 6;
        private float voiceBurstStart = -1f;
        private int voiceBurstCount;

        private bool TooManyVoicesAtOnce()
        {
            float now = Time.unscaledTime;
            if (now - voiceBurstStart > BurstWindow)
            {
                voiceBurstStart = now;
                voiceBurstCount = 0;
            }
            return ++voiceBurstCount > MaxNewVoicesPerBurst;
        }

        private void PlayInternal(Sound sound, Vector3? position, float volume, float pitch)
        {
            if (TooManyAtOnce(sound) || TooManyVoicesAtOnce()) return;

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

        // For MusicPlayer: the same synthesized, cached clip (loops are built seamless)
        public static AudioClip Clip(Sound sound) => Instance.GetClip(sound);

        private AudioClip GetClip(Sound sound)
        {
            if (!clips.TryGetValue(sound, out var clip))
            {
                var data = Synthesize(sound);
                bool loop = sound == Sound.Ambient || sound == Sound.BackgroundGameplay || sound == Sound.BackgroundShop;
                if (!loop) data = Polish(data); // loops are built seamless; fades would make them pulse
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

                case Sound.Bat: // two swishes through the air
                    return Mix(Noise(0.14f, 0.4f, lowpass: 0.2f, attack: 0.5f), Delay(Noise(0.14f, 0.45f, lowpass: 0.25f, attack: 0.5f), 0.18f));

                case Sound.BatHit: // cartoon BONK: wooden knock plus a falling boing
                    return Mix(Noise(0.06f, 0.8f, lowpass: 0.35f), Tone(320f, 160f, 0.08f, Wave.Square, 0.3f), Tone(900f, 300f, 0.35f, Wave.Sine, 0.35f, vibratoHz: 18f, vibratoDepth: 0.1f));

                case Sound.SuperJump: // springy boing upward
                    return Tone(180f, 720f, 0.4f, Wave.Sine, 0.45f, vibratoHz: 14f, vibratoDepth: 0.12f);

                case Sound.LongShovel: // stretchy rising slide
                    return Mix(Tone(150f, 1200f, 0.7f, Wave.Triangle, 0.3f), Tone(300f, 2400f, 0.7f, Wave.Sine, 0.12f));

                case Sound.OrbSpawn: // soft ping
                    return Note(1175f, 0.35f, 0f, 0.35f);

                case Sound.OrbVanish: // little pop down
                    return Tone(700f, 180f, 0.14f, Wave.Sine, 0.45f);

                case Sound.BlockBreak: // chunky crumble: low thud under a gravelly crackle and a dark dirt burst
                    return Mix(Thud(130f, 45f, 0.22f, 0.75f), Crackle(0.3f, 0.28f, 0.004f, seed: 7),
                        Noise(0.2f, 0.3f, lowpass: 0.08f), Noise(0.05f, 0.2f, lowpass: 0.3f));

                case Sound.DigSwing: // weighty whoosh: noise swept bright then dark, with a little body underneath
                    return Mix(NoiseSweep(0.24f, 0.55f, 0.03f, 0.35f, 0.04f), Tone(110f, 70f, 0.2f, Wave.Sine, 0.18f, expSweep: true));

                case Sound.CountdownBeep: // clean tick: a quick sine ping with a click on top
                    return Mix(Pluck(1250f, 0.09f, 0f, 0.4f, decay: 45f), Noise(0.008f, 0.12f, lowpass: 0.5f));

                case Sound.CountdownGo: // go horn: two-note brass chord a fifth up, with vibrato
                    return Mix(Brass(784f, 0.55f, 0f, 0.3f), Brass(1175f, 0.55f, 0f, 0.22f), Brass(1568f, 0.55f, 0f, 0.1f));

                case Sound.RoundWin: // triumphant three-note fanfare: ta-ta-taaa, landing on a full chord
                    return Mix(Brass(523f, 0.13f, 0f, 0.3f), Brass(659f, 0.13f, 0.14f, 0.3f),
                        Brass(784f, 0.8f, 0.28f, 0.3f), Brass(523f, 0.8f, 0.28f, 0.15f), Brass(392f, 0.8f, 0.28f, 0.12f),
                        Delay(Crackle(0.5f, 0.06f, 0.015f, seed: 3, bright: true), 0.28f)); // a sparkle of confetti

                case Sound.CoinPickup: // Mario-style: short B5 then a ringing E6, pulse wave
                    return Mix(Chime(988f, 0.085f, 0f, 0.2f), Chime(1319f, 0.45f, 0.08f, 0.2f));

                case Sound.Footstep: // short soft thud
                    return Mix(Thud(95f, 60f, 0.08f, 0.5f), Noise(0.05f, 0.08f, lowpass: 0.05f));

                case Sound.LandingThud: // heavier: deep thump, dirt and a few grains
                    return Mix(Thud(85f, 38f, 0.24f, 0.85f), Noise(0.16f, 0.35f, lowpass: 0.06f), Crackle(0.12f, 0.1f, 0.003f, seed: 11));

                case Sound.EliminationFall: // whooooop: long exponential slide down with a wobble and rushing air
                    return Mix(Tone(950f, 140f, 1.3f, Wave.Triangle, 0.35f, vibratoHz: 6f, vibratoDepth: 0.03f, expSweep: true),
                        NoiseSweep(1.3f, 0.25f, 0.02f, 0.12f, 0.02f));

                case Sound.FireWarn: // rising gas hiss
                    return NoiseSweep(0.9f, 0.3f, 0.06f, 0.35f, 0.25f);

                case Sound.FireJet: // roar: a dark rush with a flutter, over a low rumble
                    return Mix(Tremolo(NoiseSweep(0.8f, 0.6f, 0.05f, 0.22f, 0.04f), 16f), Tone(85f, 55f, 0.8f, Wave.Sine, 0.3f));

                case Sound.LavaWarn: // deep wobbling rumble that swells
                    return Mix(Tremolo(Noise(2f, 0.45f, lowpass: 0.02f, attack: 0.6f), 7f), Tone(55f, 95f, 2f, Wave.Sine, 0.25f, expSweep: true));

                case Sound.LavaErupt: // boom, a spray of rock and a sizzle
                    return Mix(Thud(95f, 30f, 0.6f, 0.9f), Noise(0.9f, 0.55f, lowpass: 0.05f), Crackle(0.8f, 0.3f, 0.008f, seed: 21));

                case Sound.Ignite: // whoomp
                    return Mix(NoiseSweep(0.4f, 0.5f, 0.02f, 0.4f, 0.05f), Tone(200f, 90f, 0.35f, Wave.Sine, 0.3f, expSweep: true));

                case Sound.Ambient:
                    return ProceduralMusic.Ambient(Rate);

                case Sound.BackgroundGameplay:
                    return ProceduralMusic.Gameplay(Rate);

                case Sound.BackgroundShop:
                    return ProceduralMusic.Shop(Rate);

                case Sound.CoinLost: // little falling tinkle
                    return Mix(Note(1568f, 0.2f, 0f, 0.2f), Note(1175f, 0.2f, 0.08f, 0.18f), Note(880f, 0.3f, 0.16f, 0.16f));

                case Sound.CoinBonus: // cascade of coins
                    return Mix(Note(1047f, 0.2f, 0f, 0.22f), Note(1319f, 0.2f, 0.06f, 0.22f), Note(1568f, 0.2f, 0.12f, 0.22f),
                        Note(2093f, 0.2f, 0.18f, 0.22f), Note(1568f, 0.2f, 0.24f, 0.2f), Note(2093f, 0.4f, 0.3f, 0.22f));

                case Sound.ShopBuy: // cha-ching: register bell over a short rattle
                    return Mix(Noise(0.1f, 0.3f, lowpass: 0.5f), Delay(Mix(Note(1760f, 0.4f, 0f, 0.3f), Note(2637f, 0.4f, 0f, 0.15f)), 0.08f));

                case Sound.ShopDenied: // low double buzz
                    return Mix(Tone(160f, 150f, 0.12f, Wave.Square, 0.2f), Delay(Tone(160f, 150f, 0.14f, Wave.Square, 0.2f), 0.15f));

                case Sound.Woof: // "ruff ruff": two sharp barks, the second a little higher
                    return Mix(Bark(1f, seed: 1), Delay(Bark(1.12f, seed: 2), 0.22f));

                case Sound.Earthquake: // deep rolling rumble with cracks
                    return Mix(Tremolo(Mix(Noise(1.4f, 0.8f, lowpass: 0.015f, attack: 0.1f), Tone(45f, 30f, 1.4f, Wave.Sine, 0.6f)), 8f),
                        Delay(Noise(0.08f, 0.5f, lowpass: 0.6f), 0.2f), Delay(Noise(0.08f, 0.45f, lowpass: 0.6f), 0.55f));

                case Sound.DirtToss: // underarm whoosh
                    return Noise(0.25f, 0.35f, lowpass: 0.12f, attack: 0.6f);

                case Sound.DirtSplat: // wet thud
                    return Mix(Noise(0.18f, 0.7f, lowpass: 0.07f), Tone(130f, 60f, 0.15f, Wave.Sine, 0.5f));

                case Sound.IcePatch: // crackly freeze, then a shimmer
                    return Mix(Noise(0.3f, 0.3f, lowpass: 0.9f, attack: 0.05f), Delay(Mix(Note(2349f, 0.5f, 0f, 0.18f), Note(3136f, 0.45f, 0.05f, 0.15f)), 0.15f));

                case Sound.GhostStep: // airy "wooo"
                    return Tone(420f, 620f, 0.7f, Wave.Sine, 0.3f, vibratoHz: 5f, vibratoDepth: 0.06f);

                case Sound.Meow: // "mee-ow": pitch rises then falls while the mouth opens and closes
                    return Meow(0.55f, 1f, angry: false);

                case Sound.Yowl: // a long wavering complaint
                    return Meow(1.4f, 0.85f, angry: true);

                case Sound.Swap: // a magic poof: airy burst with a rising sparkle
                    return Mix(NoiseSweep(0.35f, 0.5f, 0.05f, 0.6f, 0.1f), Delay(Tone(700f, 1800f, 0.25f, Wave.Sine, 0.25f, expSweep: true), 0.05f));

                case Sound.FuseHiss: // a crackling fuse
                    return Mix(Noise(1f, 0.25f, lowpass: 0.8f, attack: 0.05f), Crackle(1f, 0.3f, 0.02f, 7, bright: true));

                case Sound.PotatoBoom: // big cartoon explosion
                    return Mix(Noise(1.1f, 0.9f, lowpass: 0.05f, attack: 0.005f), Thud(90f, 30f, 0.6f, 0.9f), Crackle(0.8f, 0.4f, 0.03f, 3));

                case Sound.Boo: // spooky ghost "wooOOoo" with a crack at the end
                    return Mix(Tone(300f, 520f, 0.6f, Wave.Sine, 0.3f, vibratoHz: 7f, vibratoDepth: 0.12f), Delay(Noise(0.08f, 0.45f, lowpass: 0.6f), 0.45f));

                case Sound.GorillaGrunt: // "hoo-hoo": two short, deep, breathy grunts
                    return Mix(Growl(0.22f, 115f, 95f, 0.35f, 0.18f, seed: 21), Delay(Growl(0.26f, 125f, 90f, 0.35f, 0.18f, seed: 22), 0.3f));

                case Sound.GorillaRoar: // chest beat (hollow slaps, quickening), then a big rough roar
                {
                    var beats = new float[0];
                    float at = 0f;
                    for (int i = 0; i < 7; i++)
                    {
                        beats = Mix(beats, Delay(Mix(Thud(i % 2 == 0 ? 150f : 130f, 75f, 0.12f, 0.75f), Noise(0.03f, 0.25f, lowpass: 0.25f)), at));
                        at += Mathf.Lerp(0.13f, 0.08f, i / 6f);
                    }
                    return Mix(beats, Delay(Growl(1.1f, 95f, 150f, 0.7f, 0.12f, seed: 23, fallBack: 85f), at + 0.08f));
                }

                case Sound.CheetahChirp: // two high, bird-like chirps gliding up
                    return Mix(Tone(1150f, 1750f, 0.11f, Wave.Triangle, 0.3f, expSweep: true),
                        Delay(Tone(1250f, 1900f, 0.12f, Wave.Triangle, 0.28f, expSweep: true), 0.17f));

                case Sound.CheetahSnarl: // a sharp hiss that turns into a rumbling growl
                    return Mix(Noise(0.35f, 0.35f, lowpass: 0.55f, attack: 0.03f),
                        Delay(Tremolo(Growl(0.6f, 190f, 150f, 0.6f, 0.2f, seed: 24), 22f), 0.2f));

                case Sound.Pounce: // light, quick padded footfall
                    return Mix(Thud(150f, 90f, 0.05f, 0.35f), Noise(0.03f, 0.06f, lowpass: 0.08f));
            }
            return new float[Rate / 10];
        }

        private enum Wave { Sine, Square, Saw, Triangle }

        // Frequency sweep from f0 to f1 with a quick attack and exponential-ish decay.
        // expSweep glides evenly in pitch (sounds natural for big drops) instead of in Hz.
        private static float[] Tone(float f0, float f1, float seconds, Wave wave, float gain,
            float vibratoHz = 0f, float vibratoDepth = 0f, bool expSweep = false)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float f = expSweep ? f0 * Mathf.Pow(f1 / f0, t) : Mathf.Lerp(f0, f1, t);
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

        // Kick-drum style thump: sine whose pitch drops fast, hard attack, quick decay
        private static float[] Thud(float f0, float f1, float seconds, float gain)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float f = f1 + (f0 - f1) * Mathf.Exp(-t * 6f);
                phase += f / Rate;
                float env = Mathf.Min(1f, i / (Rate * 0.002f)) * Mathf.Exp(-t * 5f) * (1f - t);
                data[i] = Mathf.Sin(2f * Mathf.PI * (float)phase) * env * gain;
            }
            return data;
        }

        // Gravel / crumbling: sparse little clicks of filtered noise that thin out over time.
        // density = chance per sample of a new grain at the start.
        private static float[] Crackle(float seconds, float gain, float density, int seed, bool bright = false)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            var rng = new System.Random(seed);
            float grain = 0f, y = 0f;
            float lowpass = bright ? 0.45f : 0.18f; // dark grains: gravel, not radio static
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                if (rng.NextDouble() < density * (1f - t)) grain = 0.4f + (float)rng.NextDouble() * 0.6f;
                grain *= 0.993f; // each grain rings for ~3ms
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                y += (white - y) * lowpass;
                data[i] = y * grain * gain;
            }
            return data;
        }

        // Noise through a filter that opens from lp0 to lpPeak (at 35%) and closes to lp1: a whoosh
        private static float[] NoiseSweep(float seconds, float gain, float lp0, float lpPeak, float lp1)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            var rng = new System.Random(n + 17);
            float y = 0f, y2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float lp = t < 0.35f ? Mathf.Lerp(lp0, lpPeak, t / 0.35f) : Mathf.Lerp(lpPeak, lp1, (t - 0.35f) / 0.65f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                y += (white - y) * lp;
                y2 += (y - y2) * lp; // two poles: a smoother, airier band
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.7f)); // swells in, fades out
                data[i] = y2 * env * gain * (2f / Mathf.Max(0.05f, Mathf.Sqrt(lp)));
            }
            return data;
        }

        // A single sine ping with exponential decay, starting after `start` seconds
        private static float[] Pluck(float freq, float seconds, float start, float gain, float decay = 12f)
        {
            int offset = (int)(start * Rate);
            int n = (int)(seconds * Rate);
            var data = new float[offset + n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * decay) * Mathf.Min(1f, t * 1000f);
                data[offset + i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * gain;
            }
            return data;
        }

        // Coin chime: 25% pulse wave (the classic NES sound), bright attack, ringing decay
        private static float[] Chime(float freq, float seconds, float start, float gain)
        {
            int offset = (int)(start * Rate);
            int n = (int)(seconds * Rate);
            var data = new float[offset + n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float p = freq * t % 1f;
                float pulse = p < 0.25f ? 1f : -0.33f;
                float env = Mathf.Min(1f, t * 800f) * (0.35f + 0.65f * Mathf.Exp(-t * 18f)) * (1f - i / (float)n);
                data[offset + i] = pulse * env * gain;
            }
            return data;
        }

        // Brassy note: saw + square through a filter that opens on the attack, vibrato once it settles
        private static float[] Brass(float freq, float seconds, float start, float gain)
        {
            int offset = (int)(start * Rate);
            int n = (int)(seconds * Rate);
            var data = new float[offset + n];
            double phase = 0;
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float f = freq * (1f + (t > 0.12f ? Mathf.Sin(2f * Mathf.PI * 5.5f * t) * 0.012f : 0f));
                phase += f / Rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float raw = (2f * p - 1f) * 0.6f + (p < 0.5f ? 0.4f : -0.4f);
                float cutoff = 0.16f + 0.3f * Mathf.Exp(-t * 10f); // bright "blat" then mellower
                y += (raw - y) * cutoff;
                float env = Mathf.Min(1f, t / 0.015f) * (0.75f + 0.25f * Mathf.Exp(-t * 6f)) * Mathf.Min(1f, (n - i) / (Rate * 0.06f));
                data[offset + i] = y * env * gain;
            }
            return data;
        }

        // One dog bark: hard attack, pitch jumps up then bends down, buzzy source with breath noise,
        // filtered so it reads as a voice rather than a beep
        // A cat: a buzzy voice through a filter that opens and closes like a mouth ("m-ee-ow").
        // Pitch climbs to a peak a third of the way in, then sags; angry yowls waver and growl.
        private static float[] Meow(float seconds, float pitch, bool angry)
        {
            int n = (int)(seconds * Rate);
            var data = new float[n];
            double phase = 0;
            float y = 0f, y2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float sec = i / (float)Rate;
                float rise = t < 0.35f ? Mathf.SmoothStep(0f, 1f, t / 0.35f) : 1f - 0.45f * Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.65f);
                float f = Mathf.Lerp(480f, 820f, rise) * pitch;
                f *= 1f + Mathf.Sin(2f * Mathf.PI * (angry ? 6.5f : 4.5f) * sec) * (angry ? 0.07f : 0.02f); // waver
                phase += f / Rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float voice = 2f * p - 1f;
                // Mouth: closed (m), wide open (ee), rounder (ow)
                float open = t < 0.15f ? Mathf.Lerp(0.06f, 0.42f, t / 0.15f) : Mathf.Lerp(0.42f, 0.14f, (t - 0.15f) / 0.85f);
                y += (voice - y) * open;
                y2 += (y - y2) * Mathf.Min(1f, open * 1.6f);
                float growl = angry ? 1f - 0.3f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 38f * sec)) : 1f;
                float env = Mathf.Min(1f, t / 0.06f) * (t > 0.8f ? (1f - t) / 0.2f : 1f);
                data[i] = y2 * env * growl * 0.5f;
            }
            return data;
        }

        // A throaty animal voice: a low buzzy tone gliding f0 -> f1 (then to fallBack, if set) with
        // breath noise mixed in (roughness 0..1), through a dark filter. Grunts, roars, growls.
        private static float[] Growl(float seconds, float f0, float f1, float roughness, float attack, int seed, float fallBack = 0f)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            var rng = new System.Random(seed);
            double phase = 0;
            float y = 0f, y2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float sec = i / (float)Rate;
                float f = fallBack > 0f
                    ? (t < 0.4f ? Mathf.Lerp(f0, f1, Mathf.SmoothStep(0f, 1f, t / 0.4f)) : Mathf.Lerp(f1, fallBack, (t - 0.4f) / 0.6f))
                    : Mathf.Lerp(f0, f1, t);
                f *= 1f + Mathf.Sin(2f * Mathf.PI * 9f * sec) * 0.04f;
                phase += f / Rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float voice = 2f * p - 1f;
                float breath = (float)(rng.NextDouble() * 2.0 - 1.0);
                float src = voice * (1f - roughness * 0.6f) + breath * roughness;
                float open = Mathf.Lerp(0.08f, 0.22f, Mathf.Sin(Mathf.PI * t)); // the mouth opens mid-sound
                y += (src - y) * open;
                y2 += (y - y2) * 0.35f;
                float rattle = 1f - 0.35f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 31f * sec)); // vocal-fold rattle
                float env = Mathf.Min(1f, t / Mathf.Max(0.01f, attack)) * (t > 0.75f ? (1f - t) / 0.25f : 1f);
                data[i] = Mathf.Clamp(y2 * env * rattle * 2.2f, -0.9f, 0.9f) * 0.6f;
            }
            return data;
        }

        private static float[] Bark(float pitch, int seed)
        {
            int n = (int)(0.17f * Rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            double phase = 0;
            float y = 0f, y2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float f = (t < 0.025f ? Mathf.Lerp(330f, 640f, t / 0.025f) : Mathf.Lerp(640f, 240f, Mathf.Sqrt((t - 0.025f) / 0.145f))) * pitch;
                phase += f / Rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float voice = 2f * p - 1f;
                float breath = (float)(rng.NextDouble() * 2.0 - 1.0);
                float src = voice * 0.8f + breath * (0.25f + 0.5f * Mathf.Exp(-t * 40f)); // a rough burst at the start
                y += (src - y) * 0.35f;
                y2 += (y - y2) * 0.5f;
                float growl = 1f - 0.25f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 55f * t));
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 14f);
                data[i] = Mathf.Clamp(y2 * env * growl * 1.4f, -0.9f, 0.9f) * 0.55f;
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
            for (int i = 0; i < n; i++) data[i] = SoftClip(data[i]);
            return data;
        }

        // Untouched below 0.8, then eases into 1 instead of chopping flat (hard clipping crackles)
        private static float SoftClip(float x)
        {
            float a = Mathf.Abs(x);
            if (a <= 0.8f) return x;
            float over = (a - 0.8f) / 0.2f;
            return Mathf.Sign(x) * (0.8f + 0.2f * (over / (1f + over)));
        }

        // Final pass on every one-shot: a gentle low-pass takes the fizz off square waves and noise,
        // and short fades at both ends stop clicks
        private static float[] Polish(float[] data)
        {
            float y = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                y += (data[i] - y) * 0.55f; // rolls off above roughly 6 kHz
                data[i] = y;
            }
            int fadeIn = Mathf.Min(data.Length, Rate / 500), fadeOut = Mathf.Min(data.Length, Rate / 100);
            for (int i = 0; i < fadeIn; i++) data[i] *= i / (float)fadeIn;
            for (int i = 0; i < fadeOut; i++) data[data.Length - 1 - i] *= i / (float)fadeOut;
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
