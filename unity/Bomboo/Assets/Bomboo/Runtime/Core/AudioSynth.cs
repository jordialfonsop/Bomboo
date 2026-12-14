using System;

namespace Bomboo.Core
{
    /// <summary>The music states (VISUALS_PLAN §10, GAMEPLAY_PLAN §6).</summary>
    public enum MusicState { Silent, Lobby, Exploring, Hurry, Defused, Exploded }

    /// <summary>The main menu's sounds, and the museum's lights going off and on.</summary>
    public enum UiSound { Press, Back, Ready, Start, LightsOff, LightsOn, Hover, Unlock, Alarm, Fall, Poof, Shutter, Crack }

    /// <summary>The looping room sounds: one per wing and the Main Hall.</summary>
    public enum Ambience { Renaissance, NaturalHistory, Prehistory, Egypt, MainHall }

    /// <summary>
    /// The game's music and ambience, made in code (no audio files, all original): a quiet "museum at night" theme
    /// in D minor with a celesta, a pad and a plucked bass, in three loops (lobby, exploring, the last minute) and
    /// two endings (defused, exploded); and a soft loop for each wing. Pure functions over float samples (mono,
    /// <see cref="Rate"/> Hz, peaks normalised to <see cref="Peak"/>), so they are tested without Unity and built
    /// off the main thread. Loops wrap their note tails around, so they repeat without a seam.
    /// </summary>
    public static class AudioSynth
    {
        public const int Rate = 22050;
        public const float Peak = 0.5f;

        // ---------- The theme ----------

        // Four bars: Dm(add9) · B♭maj7 · Gm7 · A7sus4→A. MIDI note numbers, low to high.
        static readonly int[][] Chords =
        {
            new[] { 50, 57, 62, 64, 65 },     // D  A  D  E  F
            new[] { 46, 57, 62, 65, 69 },     // B♭ A  D  F  A
            new[] { 43, 58, 62, 65, 67 },     // G  B♭ D  F  G
            new[] { 45, 57, 62, 64, 67 },     // A  A  D  E  G  (sus, resolves on the last beat)
        };
        static readonly int[] Roots = { 38, 34, 31, 33 };
        // The celesta's tune: one note per eighth (-1 = rest), 8 per bar.
        static readonly int[][] Tune =
        {
            new[] { 74, -1, 77, 76, 74, -1, 69, -1 },
            new[] { 70, -1, 74, 77, 81, -1, 77, -1 },
            new[] { 79, -1, 77, 74, 70, -1, 74, 72 },
            new[] { 73, -1, 76, 79, 81, 79, 76, 73 },
        };

        static float Hz(int midi) => 440f * (float)Math.Pow(2, (midi - 69) / 12.0);

        /// <summary>A whole loop of the theme for <paramref name="state"/> (Lobby, Exploring or Hurry).</summary>
        /// <param name="stage">For <see cref="MusicState.Exploring"/>: how far into the run (0 = the first exhibit, 4 =
        /// the finale). Each stage keeps everything before it and adds a layer: an answering bell line, a soft hi-hat
        /// and walking bass, a chord arpeggio, then a pulse and a little more tempo.</param>
        public static float[] Loop(MusicState state, int stage = 0)
        {
            stage = state == MusicState.Exploring ? Math.Max(0, Math.Min(4, stage)) : 0;
            float bpm = state == MusicState.Hurry ? 116f : state == MusicState.Exploring ? 84f + stage * 3f : 66f;
            float beat = 60f / bpm, bar = beat * 4;
            var buf = new float[(int)(bar * 4 * Rate)];
            for (int b = 0; b < 4; b++)
            {
                float t0 = b * bar;
                // Pad: every voice of the chord, slow swell, two detuned sines.
                foreach (var n in Chords[b])
                    Pad(buf, t0, bar * 1.15f, Hz(n), state == MusicState.Lobby ? 0.06f : 0.045f);
                if (b == 3) Pad(buf, t0 + bar * 0.75f, bar * 0.4f, Hz(61), 0.035f);   // the C♯ that resolves to D

                if (state == MusicState.Lobby)
                {
                    // Sparse celesta: the tune's first and fifth eighths only.
                    for (int i = 0; i < 8; i += 4)
                        if (Tune[b][i] >= 0) Bell(buf, t0 + i * beat / 2, Hz(Tune[b][i]), 0.11f, 2.4f);
                }
                else
                {
                    for (int i = 0; i < 8; i++)
                        if (Tune[b][i] >= 0) Bell(buf, t0 + i * beat / 2, Hz(Tune[b][i]), 0.09f, state == MusicState.Hurry ? 0.9f : 1.6f);
                    // Plucked bass: quarters, eighths in the last minute.
                    int steps = state == MusicState.Hurry ? 8 : 4;
                    for (int i = 0; i < steps; i++)
                    {
                        int note = Roots[b] + (i % 2 == 1 && state == MusicState.Hurry ? 12 : 0);
                        Pluck(buf, t0 + i * bar / steps, Hz(note + 12), 0.2f, state == MusicState.Hurry ? 0.25f : 0.45f);
                    }
                    if (state == MusicState.Hurry)
                        for (int i = 0; i < 16; i++) Tick(buf, t0 + i * beat / 4, i % 4 == 0 ? 0.05f : 0.025f, 3600);
                    if (stage >= 1)   // an answering bell an octave up, a sixteenth after the tune's off-beats
                        for (int i = 1; i < 8; i += 2)
                            if (Tune[b][i] >= 0) Bell(buf, t0 + i * beat / 2 + beat / 4, Hz(Tune[b][i] + 12), 0.04f, 1.1f);
                    if (stage >= 2)   // a soft hi-hat on the eighths and a walking bass between the roots
                    {
                        for (int i = 0; i < 8; i++) Tick(buf, t0 + i * beat / 2, i % 2 == 0 ? 0.03f : 0.018f, 5200);
                        for (int i = 1; i < 4; i += 2) Pluck(buf, t0 + i * beat + beat / 2, Hz(Roots[b] + 19), 0.12f, 0.3f);
                    }
                    if (stage >= 3)   // the chord broken into a rising sixteenth-note arpeggio
                    {
                        var chord = Chords[b];
                        for (int i = 0; i < 16; i++) Pluck(buf, t0 + i * beat / 4, Hz(chord[i % chord.Length] + 24), 0.035f, 0.18f);
                    }
                    if (stage >= 4)   // a low pulse on every beat: the finale
                        for (int i = 0; i < 4; i++) Pluck(buf, t0 + i * beat, Hz(Roots[b]), 0.22f, 0.22f);
                }
            }
            return Normalise(LowPass(buf, 5200));
        }

        /// <summary>A one-shot ending: Defused (a bright resolution in D major) or Exploded (a deep boom).</summary>
        public static float[] Ending(MusicState state)
        {
            var buf = new float[(int)(5f * Rate)];
            if (state == MusicState.Defused)
            {
                int[] arp = { 62, 66, 69, 74, 78, 81, 86 };
                for (int i = 0; i < arp.Length; i++) Bell(buf, i * 0.11f, Hz(arp[i]), 0.12f, 2.5f, wrap: false);
                foreach (var n in new[] { 50, 57, 62, 66, 69 }) Pad(buf, 0.6f, 4.2f, Hz(n), 0.07f, wrap: false);
            }
            else
            {
                var rng = new Random(7);
                float lp = 0, lp2 = 0;
                for (int i = 0; i < buf.Length; i++)
                {
                    float t = i / (float)Rate;
                    float env = (float)Math.Exp(-t * 1.4f) * Math.Min(1f, t * 200f);
                    float noise = (float)(rng.NextDouble() * 2 - 1);
                    lp += (noise - lp) * 0.04f;            // a rumble
                    lp2 += (lp - lp2) * 0.08f;
                    float sub = (float)Math.Sin(2 * Math.PI * (55 - 25 * Math.Min(1, t / 2)) * t) * (float)Math.Exp(-t * 0.9f);
                    buf[i] = lp2 * 5f * env + sub * 0.6f;
                }
                // Then the theme's first chord, low and fading in: the museum, quiet again.
                foreach (var n in new[] { 38, 50, 57 }) Pad(buf, 2.2f, 2.8f, Hz(n), 0.05f, wrap: false);
            }
            return Normalise(buf);
        }

        // ---------- The main menu and the lights ----------

        /// <summary>A one-shot for the main menu or the museum's lights (in the theme's key, D minor).</summary>
        public static float[] Ui(UiSound sound)
        {
            float seconds = sound switch
            {
                UiSound.Press => 0.35f, UiSound.Back => 0.45f, UiSound.Ready => 1.6f, UiSound.Start => 2.6f, UiSound.Hover => 0.12f,
                UiSound.Unlock => 2.2f, UiSound.Alarm => 2.5f, UiSound.Fall => 2.2f, UiSound.Poof => 0.35f, UiSound.Crack => 0.9f, UiSound.Shutter => 1.7f, _ => 1.8f,
            };
            var buf = new float[(int)(seconds * Rate)];
            switch (sound)
            {
                case UiSound.Press:   // a soft wooden key: a high pluck with a click
                    Tick(buf, 0, 0.25f, 2600);
                    Pluck(buf, 0.005f, Hz(81), 0.3f, 0.3f);
                    break;
                case UiSound.Back:    // the same, falling
                    Tick(buf, 0, 0.2f, 2000);
                    Pluck(buf, 0.005f, Hz(76), 0.3f, 0.18f);
                    Pluck(buf, 0.1f, Hz(69), 0.3f, 0.3f);
                    break;
                case UiSound.Ready:   // two celesta notes, up a fifth
                    Bell(buf, 0, Hz(86), 0.3f, 1.2f, wrap: false);
                    Bell(buf, 0.13f, Hz(93), 0.3f, 1.3f, wrap: false);
                    break;
                case UiSound.Start:   // the theme's first chord swelling under a rising celesta arpeggio
                    int[] arp = { 62, 65, 69, 74, 77, 81 };
                    for (int i = 0; i < arp.Length; i++) Bell(buf, i * 0.09f, Hz(arp[i]), 0.16f, 1.6f, wrap: false);
                    foreach (var n in new[] { 38, 50, 57, 62 }) Pad(buf, 0.1f, 2.4f, Hz(n), 0.08f, wrap: false);
                    break;
                case UiSound.LightsOff:
                case UiSound.LightsOn:   // a big breaker switch in an empty hall: a click, a low thump, a little rumble
                    var rng = new Random(sound == UiSound.LightsOff ? 11 : 12);
                    float lp = 0;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lp += ((float)(rng.NextDouble() * 2 - 1) - lp) * 0.05f;
                        float thump = (float)Math.Sin(2 * Math.PI * (sound == UiSound.LightsOff ? 62 : 74) * t) * (float)Math.Exp(-t * 9);
                        buf[i] += thump * 0.9f + lp * 3f * (float)Math.Exp(-t * 3.5f) * Math.Min(1f, t * 300f);
                    }
                    Tick(buf, 0, 0.6f, 1800);
                    Tick(buf, 0.018f, 0.4f, 900);
                    if (sound == UiSound.LightsOn)   // and the lamps humming back
                        foreach (var n in new[] { 50, 57 }) Pad(buf, 0.2f, 1.5f, Hz(n), 0.05f, wrap: false);
                    break;
                case UiSound.Hover:   // the menu: a finger near a button, a faint high tick
                    Tick(buf, 0, 0.12f, 3400);
                    break;
                case UiSound.Unlock:   // the key turns (three clicks and a clunk), then the light comes on: a rising major chord
                    for (int k = 0; k < 3; k++) Tick(buf, k * 0.07f, 0.5f - k * 0.1f, 2200 - k * 300);
                    for (int i = 0; i < (int)(0.25f * Rate); i++)
                    {
                        float t = i / (float)Rate;
                        buf[i + (int)(0.22f * Rate)] += (float)Math.Sin(2 * Math.PI * 95 * t) * (float)Math.Exp(-t * 14) * 0.8f;
                    }
                    int[] chord = { 62, 66, 69, 74, 78 };
                    for (int i = 0; i < chord.Length; i++) Bell(buf, 0.4f + i * 0.07f, Hz(chord[i]), 0.18f, 1.4f, wrap: false);
                    foreach (var n in new[] { 50, 62, 66 }) Pad(buf, 0.45f, 1.6f, Hz(n), 0.06f, wrap: false);
                    break;
                case UiSound.Alarm:   // the safe's alarm: a two-tone siren, pulsing
                    for (int i = 0; i < buf.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float hz = (int)(t / 0.25f) % 2 == 0 ? 880 : 660;
                        float ph = t % 0.25f;
                        float gate = ph < 0.2f ? Math.Min(1f, ph * 60f) : Math.Max(0f, 1f - (ph - 0.2f) * 60f);   // a short gap between tones
                        float sq = (float)Math.Sin(2 * Math.PI * hz * t) * 0.7f + Math.Sign(Math.Sin(2 * Math.PI * hz * t)) * 0.12f;
                        buf[i] += sq * 0.3f * gate;
                    }
                    break;
                case UiSound.Fall:   // the floor gives way: a crack, a deep rumble and falling stone
                {
                    var rf = new Random(21);
                    float lpf = 0;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lpf += ((float)(rf.NextDouble() * 2 - 1) - lpf) * 0.03f;
                        float sweep = (float)Math.Sin(2 * Math.PI * (70 - 40 * t) * t) * (float)Math.Exp(-t * 1.6f);
                        buf[i] += lpf * 4f * (float)Math.Exp(-t * 1.2f) + sweep * 0.7f;
                    }
                    Tick(buf, 0, 0.9f, 1500);
                    Tick(buf, 0.03f, 0.6f, 700);
                    for (int k = 0; k < 6; k++) Tick(buf, 0.3f + k * 0.17f + (float)rf.NextDouble() * 0.05f, 0.25f, 500 + rf.Next(600));
                    break;
                }
                case UiSound.Crack:   // a marble ball breaking on the floor: a sharp crack, then pieces skittering
                {
                    var rc = new Random(23);
                    float hp = 0, last = 0;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float n = (float)(rc.NextDouble() * 2 - 1);
                        hp = 0.8f * (hp + n - last);   // bright, stony noise
                        last = n;
                        buf[i] += hp * 0.9f * (float)Math.Exp(-t * 45) * Math.Min(1f, t * 2000f);
                    }
                    Tick(buf, 0f, 0.8f, 2600);
                    Tick(buf, 0.006f, 0.5f, 1700);
                    for (int k = 0; k < 9; k++) Tick(buf, 0.08f + k * 0.07f + (float)rc.NextDouble() * 0.04f, 0.32f * (1 - k / 10f), 1800 + rc.Next(2200));
                    break;
                }
                case UiSound.Poof:   // a missed ball vanishing: a soft puff of air
                {
                    var rp = new Random(22);
                    float lpp = 0;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        float t = i / (float)Rate;
                        lpp += ((float)(rp.NextDouble() * 2 - 1) - lpp) * 0.2f;
                        buf[i] += lpp * (float)Math.Exp(-t * 14) * Math.Min(1f, t * 200f);
                    }
                    break;
                }
                case UiSound.Shutter:   // a steel shutter rolling up: a rattling rumble that rises and stops with a clank
                {
                    var rs = new Random(23);
                    for (int i = 0; i < buf.Length; i++)
                    {
                        float t = i / (float)Rate;
                        float env = t < 1.3f ? Math.Min(1f, t * 6f) : (float)Math.Exp(-(t - 1.3f) * 20);
                        float rattle = (float)Math.Sin(2 * Math.PI * (30 + 14 * t) * t) > 0.6 ? 1f : 0f;
                        buf[i] += ((float)(rs.NextDouble() * 2 - 1) * 0.25f * rattle + (float)Math.Sin(2 * Math.PI * 70 * t) * 0.15f) * env;
                    }
                    Tick(buf, 1.3f, 0.7f, 900);
                    Tick(buf, 1.32f, 0.5f, 400);
                    break;
                }
            }
            for (int i = buf.Length - 200; i < buf.Length; i++) buf[i] *= (buf.Length - i) / 200f;   // no click at the end
            return Normalise(buf);
        }

        // ---------- Ambience ----------

        /// <summary>A loop of a wing's room sound (8 s).</summary>
        public static float[] Room(Ambience room)
        {
            var buf = new float[8 * Rate];
            var rng = new Random(100 + (int)room);
            switch (room)
            {
                case Ambience.Renaissance:   // a quiet gallery: room tone and an old clock
                    Noise(buf, rng, 0.02f, 0.3f, 0f);
                    for (int s = 0; s < 8; s++) Tick(buf, s, 0.12f, s % 2 == 0 ? 1900 : 1500);
                    break;
                case Ambience.NaturalHistory:   // the hall of skeletons: wind high up in the roof
                    Noise(buf, rng, 0.06f, 0.08f, 0.6f);
                    Drone(buf, 98, 0.03f);
                    break;
                case Ambience.Prehistory:   // a cave: a low drone and water dripping
                    Drone(buf, 55, 0.07f);
                    Drone(buf, 82.4f, 0.04f);
                    Noise(buf, rng, 0.015f, 0.2f, 0.3f);
                    for (int i = 0; i < 6; i++) Drip(buf, (float)(rng.NextDouble() * 7.8), 900 + (float)rng.NextDouble() * 700);
                    break;
                case Ambience.Egypt:   // a tomb: desert wind through the stones, a low fifth
                    Noise(buf, rng, 0.05f, 0.15f, 1f);
                    Drone(buf, 73.4f, 0.04f);
                    Drone(buf, 110f, 0.025f);
                    break;
                case Ambience.MainHall:   // a big hall: deep room tone
                    Noise(buf, rng, 0.03f, 0.05f, 0.25f);
                    Drone(buf, 49, 0.04f);
                    break;
            }
            return Normalise(buf);
        }

        // ---------- Voices ----------

        /// <summary>A soft pad note: attack and release of a third of its length each, two sines 0.3 % apart.</summary>
        static void Pad(float[] buf, float start, float length, float hz, float amp, bool wrap = true)
        {
            int n = (int)(length * Rate), s0 = (int)(start * Rate);
            double w1 = 2 * Math.PI * hz / Rate, w2 = w1 * 1.003;
            for (int i = 0; i < n; i++)
            {
                float x = i / (float)n;
                float env = x < 0.33f ? x / 0.33f : x > 0.66f ? (1 - x) / 0.34f : 1f;
                env *= env;
                float v = (float)(Math.Sin(w1 * i) + 0.6 * Math.Sin(w2 * i)) * amp * env;
                Add(buf, s0 + i, v, wrap);
            }
        }

        /// <summary>
        /// A steady hum for a room loop: two sines a little apart. Rounded to whole cycles per loop so it repeats
        /// without a seam.
        /// </summary>
        static void Drone(float[] buf, float hz, float amp)
        {
            float seconds = buf.Length / (float)Rate;
            double w1 = 2 * Math.PI * Math.Round(hz * seconds) / buf.Length, w2 = 2 * Math.PI * (Math.Round(hz * seconds) + 1) / buf.Length;
            for (int i = 0; i < buf.Length; i++) buf[i] += (float)(Math.Sin(w1 * i) + 0.5 * Math.Sin(w2 * i)) * amp;
        }

        /// <summary>A celesta-like bell: a sine with a little 2nd and 4th harmonic, quick attack, long decay.</summary>
        static void Bell(float[] buf, float start, float hz, float amp, float decay, bool wrap = true)
        {
            int n = (int)(decay * Rate), s0 = (int)(start * Rate);
            double w = 2 * Math.PI * hz / Rate;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = (float)Math.Exp(-t * 4.5f / decay) * Math.Min(1f, t * 400f);
                float v = (float)(Math.Sin(w * i) + 0.3 * Math.Sin(2 * w * i) * Math.Exp(-t * 8) + 0.12 * Math.Sin(4 * w * i) * Math.Exp(-t * 14)) * amp * env;
                Add(buf, s0 + i, v, wrap);
            }
        }

        /// <summary>A plucked double-bass note.</summary>
        static void Pluck(float[] buf, float start, float hz, float amp, float length)
        {
            int n = (int)(length * Rate), s0 = (int)(start * Rate);
            double w = 2 * Math.PI * hz / Rate;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = (float)Math.Exp(-t * 7f) * Math.Min(1f, t * 300f);
                Add(buf, s0 + i, (float)(Math.Sin(w * i) + 0.25 * Math.Sin(2 * w * i)) * amp * env, true);
            }
        }

        /// <summary>A short click, like a clock's tick.</summary>
        static void Tick(float[] buf, float start, float amp, float hz)
        {
            int n = (int)(0.03f * Rate), s0 = (int)(start * Rate);
            double w = 2 * Math.PI * hz / Rate;
            for (int i = 0; i < n; i++)
                Add(buf, s0 + i, (float)(Math.Sin(w * i) * Math.Exp(-i / (0.004 * Rate))) * amp, true);
        }

        /// <summary>A water drop: a quick upward chirp.</summary>
        static void Drip(float[] buf, float start, float hz)
        {
            int n = (int)(0.08f * Rate), s0 = (int)(start * Rate);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                phase += 2 * Math.PI * hz * (1 + t * 12) / Rate;
                Add(buf, s0 + i, (float)(Math.Sin(phase) * Math.Exp(-t * 60)) * 0.06f, true);
            }
        }

        /// <summary>
        /// Filtered noise: <paramref name="amp"/> loud, <paramref name="tone"/> (0–1) from a deep rumble to a hiss,
        /// swelling slowly by <paramref name="swell"/> (0 = steady). The swell's period divides the buffer, so it loops.
        /// </summary>
        static void Noise(float[] buf, Random rng, float amp, float tone, float swell)
        {
            float lp = 0, lp2 = 0, k = 0.005f + tone * 0.2f;
            int n = buf.Length, f = Rate / 20;
            var noise = new float[n + f];   // f samples past the end: how the noise would go on
            for (int i = -Rate; i < n + f; i++)   // a second first, so the filter has settled
            {
                float x = (float)(rng.NextDouble() * 2 - 1);
                lp += (x - lp) * k;
                lp2 += (lp - lp2) * k;
                if (i >= 0) noise[i] = lp2;
            }
            // Fade that continuation into the start: the end flows into sample 0 as it would have into sample n.
            for (int i = 0; i < f; i++) { float a = i / (float)f; noise[i] = noise[i] * a + noise[n + i] * (1 - a); }
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float mod = 1f - swell * 0.5f * (1f + (float)Math.Cos(2 * Math.PI * t * 2));
                buf[i] += noise[i] * amp * 12f / (0.3f + tone) * mod;
            }
        }

        static void Add(float[] buf, int i, float v, bool wrap)
        {
            if (i < buf.Length) buf[i] += v;
            else if (wrap) buf[i % buf.Length] += v;
        }

        static float[] LowPass(float[] buf, float hz)
        {
            float k = (float)(1 - Math.Exp(-2 * Math.PI * hz / Rate)), y = 0;
            for (int pass = 0; pass < 2; pass++)   // the second pass starts warm, so the loop has no seam
                for (int i = 0; i < buf.Length; i++)
                {
                    y += (buf[i] - y) * k;
                    if (pass == 1) buf[i] = y;
                }
            return buf;
        }

        /// <summary>Scales to <see cref="Peak"/>. Also used by the tests.</summary>
        public static float[] Normalise(float[] buf)
        {
            float max = 0;
            foreach (var v in buf) max = Math.Max(max, Math.Abs(v));
            if (max > 1e-6f)
            {
                float g = Peak / max;
                for (int i = 0; i < buf.Length; i++) buf[i] *= g;
            }
            return buf;
        }

        /// <summary>The root-mean-square level, for the tests and the log.</summary>
        public static float Rms(float[] buf)
        {
            double sum = 0;
            foreach (var v in buf) sum += v * v;
            return buf.Length == 0 ? 0 : (float)Math.Sqrt(sum / buf.Length);
        }
    }
}
