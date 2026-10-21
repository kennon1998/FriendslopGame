using UnityEngine;

namespace Friendslop.Audio
{
    // Looping background tracks and round ambience, composed in code like the rest of SoundFx
    // (no audio files to import or license). Each loop is written into a fixed-length buffer and
    // any note that rings past the end wraps around to the start, so the clip repeats seamlessly.
    // SoundFx turns these into clips; MusicPlayer plays them.
    public static class ProceduralMusic
    {
        const int Rest = -1;

        // ===================== Gameplay: upbeat chiptune =====================
        // C major, I - vi - IV - V, 150 BPM, 8 bars. Pulse-wave lead, octave-bouncing bass,
        // a quiet 16th-note arpeggio and a kick / snare / hat beat.

        static readonly int[] GameRoots = { 48, 45, 41, 43 };      // C3 A2 F2 G2 (MIDI note numbers)
        static readonly int[][] GameChords = { new[] { 0, 4, 7 }, new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 } };
        // One MIDI note per eighth; bars 1-4 then bars 5-8
        static readonly int[] GameLead =
        {
            72, Rest, 76, 79,   76, Rest, 74, 72,      72, Rest, 76, 77,   76, 74, 72, Rest,
            77, Rest, 76, 74,   72, Rest, 69, 72,      74, Rest, 76, 74,   71, Rest, 67, Rest,
            79, Rest, 77, 76,   77, 76, 74, Rest,      76, Rest, 72, 76,   79, Rest, 81, Rest,
            81, 79, 77, 76,     77, Rest, 74, Rest,    79, Rest, 77, 74,   72, Rest, Rest, Rest,
        };

        public static float[] Gameplay(int rate)
        {
            const float bpm = 150f;
            float eighth = 60f / bpm / 2f;
            const int bars = 8;
            var buf = new float[Mathf.RoundToInt(bars * 8 * eighth * rate)];
            var rng = new System.Random(150);

            for (int step = 0; step < bars * 8; step++)
            {
                float t = step * eighth;
                int bar = step / 8, beatStep = step % 8;
                int root = GameRoots[bar % 4];
                var chord = GameChords[bar % 4];

                // Bass: root, octave, root, octave...
                AddPulse(buf, rate, t, eighth * 0.85f, Freq(root + (beatStep % 2 == 0 ? 0 : 12)), 0.5f, 0.11f);

                // Arpeggio: two 16ths per eighth, climbing through the chord two octaves up
                for (int k = 0; k < 2; k++)
                {
                    int idx = (beatStep * 2 + k) % chord.Length;
                    AddPulse(buf, rate, t + k * eighth / 2f, eighth * 0.45f, Freq(root + 24 + chord[idx]), 0.125f, 0.035f);
                }

                // Lead: held into a following rest so phrases breathe
                int note = GameLead[step];
                if (note != Rest)
                {
                    bool restNext = GameLead[(step + 1) % GameLead.Length] == Rest;
                    AddPulse(buf, rate, t, eighth * (restNext ? 1.8f : 0.95f), Freq(note), 0.25f, 0.085f, vibrato: true);
                }

                // Drums
                if (beatStep == 0 || beatStep == 4 || (beatStep == 7 && bar % 2 == 1)) AddKick(buf, rate, t, 0.5f);
                if (beatStep == 2 || beatStep == 6) AddNoiseHit(buf, rate, t, 0.12f, 0.13f, 0.3f, rng);    // snare
                AddNoiseHit(buf, rate, t, 0.025f, beatStep % 2 == 1 ? 0.035f : 0.018f, 0.6f, rng, highpass: true); // hat
            }
            return Finish(buf);
        }

        // ===================== Shop / lobby: calm loop =====================
        // Fmaj7 - Em7 - Dm7 - Cmaj7, 92 BPM, 8 bars. Soft pad, round sine bass, a music-box melody
        // and a quiet shaker.

        static readonly int[][] ShopChords =
        {
            new[] { 53, 57, 60, 64 }, // Fmaj7
            new[] { 52, 55, 59, 62 }, // Em7
            new[] { 50, 53, 57, 60 }, // Dm7
            new[] { 48, 52, 55, 59 }, // Cmaj7
        };
        static readonly int[] ShopMelody =
        {
            77, Rest, 81, Rest, 84, Rest, 81, Rest,    79, Rest, 76, Rest, 74, Rest, 76, Rest,
            77, Rest, 74, Rest, 72, Rest, 69, Rest,    71, Rest, 72, Rest, 76, Rest, Rest, Rest,
            84, Rest, 81, 77,   76, Rest, 77, Rest,    79, Rest, 83, Rest, 79, Rest, 76, Rest,
            74, Rest, 77, 81,   79, Rest, 77, Rest,    76, Rest, 74, Rest, 72, Rest, Rest, Rest,
        };

        public static float[] Shop(int rate)
        {
            const float bpm = 92f;
            float beat = 60f / bpm, eighth = beat / 2f, barLength = beat * 4f;
            const int bars = 8;
            var buf = new float[Mathf.RoundToInt(bars * barLength * rate)];
            var rng = new System.Random(92);

            for (int bar = 0; bar < bars; bar++)
            {
                float t = bar * barLength;
                var chord = ShopChords[bar % 4];
                foreach (int n in chord)
                    AddSoft(buf, rate, t, barLength * 1.05f, Freq(n), 0.028f, attack: 0.35f, release: 0.5f, triangle: true);
                // Bass on beats 1 and 3
                AddSoft(buf, rate, t, beat * 1.8f, Freq(chord[0] - 12), 0.12f, attack: 0.02f, release: 0.3f);
                AddSoft(buf, rate, t + beat * 2f, beat * 1.8f, Freq(chord[0] - 12 + 7), 0.09f, attack: 0.02f, release: 0.3f);
            }

            for (int step = 0; step < bars * 8; step++)
            {
                float t = step * eighth;
                int note = ShopMelody[step];
                if (note != Rest) AddBell(buf, rate, t, beat * 1.6f, Freq(note), 0.07f);
                if (step % 2 == 1) AddNoiseHit(buf, rate, t, 0.05f, 0.012f, 0.5f, rng, highpass: true); // shaker
            }
            return Finish(buf);
        }

        // ===================== Ambient: wind and a low hum =====================

        public static float[] Ambient(int rate)
        {
            const float seconds = 8f; // the hum and the gusts all complete whole cycles in 8s
            int n = Mathf.RoundToInt(seconds * rate);
            int fade = rate / 2;
            var noise = new float[n + fade];
            var rng = new System.Random(8);
            float brown = 0f, y = 0f;
            for (int i = 0; i < noise.Length; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = (brown + 0.02f * white) / 1.02f; // deep rumbling noise
                y += (brown - y) * 0.05f; // dark: a low rush, not hiss
                noise[i] = y * 14f;
            }

            var buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                // Crossfade the extra tail into the start so the noise loops without a click
                float w = i < fade ? noise[i] * (i / (float)fade) + noise[n + i] * (1f - i / (float)fade) : noise[i];
                float t = i / (float)rate;
                float gust = 0.55f + 0.3f * Mathf.Sin(2f * Mathf.PI * t / seconds) + 0.15f * Mathf.Sin(2f * Mathf.PI * 3f * t / seconds + 1f);
                float hum = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.05f + Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.015f;
                buf[i] = w * gust * 0.5f + hum;
            }
            return Finish(buf);
        }

        // ===================== Instruments =====================

        static float Freq(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        // Pulse wave (duty 0.5 = square, 0.25 / 0.125 = thinner NES tones) with a short pluck envelope.
        // Smoothed by a one-pole filter so the edges don't fizz (raw square waves alias into static).
        static void AddPulse(float[] buf, int rate, float start, float seconds, float freq, float duty, float gain, bool vibrato = false)
        {
            int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt(seconds * rate);
            double phase = 0;
            float smooth = 0f;
            float k = Mathf.Clamp01(freq * 16f / rate); // brighter for high notes, mellow for the bass
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float f = vibrato && t > 0.12f ? freq * (1f + Mathf.Sin(2f * Mathf.PI * 6f * t) * 0.006f) : freq;
                phase += f / rate;
                float p = (float)(phase - System.Math.Floor(phase));
                float env = Mathf.Min(1f, t / 0.003f) * (0.7f + 0.3f * Mathf.Exp(-t * 18f)) * Mathf.Min(1f, (n - i) / (rate * 0.012f));
                smooth += ((p < duty ? 1f : -1f) - smooth) * Mathf.Max(0.1f, k);
                buf[(s0 + i) % buf.Length] += smooth * env * gain * 1.2f;
            }
        }

        // Sine or triangle with slow attack / release: pads and bass
        static void AddSoft(float[] buf, int rate, float start, float seconds, float freq, float gain, float attack, float release, bool triangle = false)
        {
            int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt(seconds * rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float p = freq * t % 1f;
                float wave = triangle ? 1f - 4f * Mathf.Abs(p - 0.5f) : Mathf.Sin(2f * Mathf.PI * p);
                float env = Mathf.Min(1f, t / attack) * Mathf.Min(1f, (seconds - t) / release);
                buf[(s0 + i) % buf.Length] += wave * env * gain;
            }
        }

        // Music-box note: sine + a quiet upper partial, struck and ringing out
        static void AddBell(float[] buf, int rate, float start, float seconds, float freq, float gain)
        {
            int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt(seconds * rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 3.5f) * Mathf.Min(1f, (n - i) / (rate * 0.05f));
                float s = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * Mathf.Exp(-t * 8f);
                buf[(s0 + i) % buf.Length] += s * env * gain;
            }
        }

        static void AddKick(float[] buf, int rate, float start, float gain)
        {
            int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt(0.16f * rate);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                phase += (50f + 110f * Mathf.Exp(-t * 35f)) / rate;
                float env = Mathf.Min(1f, t / 0.001f) * Mathf.Exp(-t * 22f);
                buf[(s0 + i) % buf.Length] += Mathf.Sin(2f * Mathf.PI * (float)phase) * env * gain;
            }
        }

        // Snare / hat / shaker: a burst of filtered noise. highpass keeps only the fizz.
        static void AddNoiseHit(float[] buf, int rate, float start, float seconds, float gain, float lowpass, System.Random rng, bool highpass = false)
        {
            int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt(seconds * rate);
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                y += (white - y) * lowpass;
                float s = highpass ? white - y * 0.9f : y;
                float env = Mathf.Exp(-(i / (float)n) * 5f);
                buf[(s0 + i) % buf.Length] += s * env * gain;
            }
        }

        // Gentle limiter so stacked notes never clip harshly
        static float[] Finish(float[] buf)
        {
            for (int i = 0; i < buf.Length; i++)
                buf[i] = buf[i] / (1f + Mathf.Abs(buf[i]) * 0.6f);
            return buf;
        }
    }
}
