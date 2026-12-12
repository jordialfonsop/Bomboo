using System;
using System.Linq;
using Bomboo.Core;
using NUnit.Framework;

namespace Bomboo.Tests
{
    public class AudioTests
    {
        static void AssertClean(float[] buf, string what)
        {
            Assert.IsTrue(buf.All(v => !float.IsNaN(v) && !float.IsInfinity(v)), $"{what}: no NaN");
            Assert.LessOrEqual(buf.Max(Math.Abs), AudioSynth.Peak + 1e-4f, $"{what}: peak");
            float rms = AudioSynth.Rms(buf);
            Assert.Greater(rms, 0.02f, $"{what}: audible");
            Assert.Less(rms, 0.35f, $"{what}: not a wall of sound");
        }

        [TestCase(MusicState.Lobby, 66f)]
        [TestCase(MusicState.Exploring, 84f)]
        [TestCase(MusicState.Hurry, 116f)]
        public void Music_loops_are_four_bars_and_seamless(MusicState state, float bpm)
        {
            var buf = AudioSynth.Loop(state);
            Assert.AreEqual((int)(60f / bpm * 16 * AudioSynth.Rate), buf.Length, "four bars of four beats");
            AssertClean(buf, state.ToString());
            // Where the loop wraps, the wave continues: the jump is no bigger than between neighbouring samples.
            float wrap = Math.Abs(buf[0] - buf[buf.Length - 1]);
            float typical = 0;
            for (int i = 1; i < buf.Length; i++) typical = Math.Max(typical, Math.Abs(buf[i] - buf[i - 1]));
            Assert.LessOrEqual(wrap, typical + 1e-4f, "no click where it loops");
        }

        [Test]
        public void Last_minute_is_busier_than_the_lobby()
        {
            float Busy(float[] b) { float s = 0; for (int i = 1; i < b.Length; i++) s += Math.Abs(b[i] - b[i - 1]); return s / b.Length; }
            Assert.Greater(Busy(AudioSynth.Loop(MusicState.Hurry)), Busy(AudioSynth.Loop(MusicState.Lobby)));
        }

        [TestCase(MusicState.Defused)]
        [TestCase(MusicState.Exploded)]
        public void Endings_fade_out(MusicState state)
        {
            var buf = AudioSynth.Ending(state);
            AssertClean(buf, state.ToString());
            var tail = buf.Skip(buf.Length - AudioSynth.Rate / 10).ToArray();
            Assert.Less(AudioSynth.Rms(tail), 0.01f, "silent by the end");
        }

        [Test]
        public void Every_room_has_a_quiet_seamless_loop()
        {
            foreach (Ambience room in Enum.GetValues(typeof(Ambience)))
            {
                var buf = AudioSynth.Room(room);
                Assert.AreEqual(8 * AudioSynth.Rate, buf.Length);
                AssertClean(buf, room.ToString());
                Assert.Less(Math.Abs(buf[0] - buf[buf.Length - 1]), 0.08f, $"{room}: no click where it loops");
            }
        }

        [Test]
        public void Every_menu_and_light_sound_is_short_clean_and_ends_quietly()
        {
            foreach (UiSound sound in Enum.GetValues(typeof(UiSound)))
            {
                var buf = AudioSynth.Ui(sound);
                Assert.Less(buf.Length, 3 * AudioSynth.Rate, $"{sound}: a short one-shot");
                AssertClean(buf, sound.ToString());
                Assert.Less(Math.Abs(buf[buf.Length - 1]), 0.01f, $"{sound}: no click at the end");
            }
        }

        [Test]
        public void The_same_every_time()
        {
            CollectionAssert.AreEqual(AudioSynth.Room(Ambience.Prehistory), AudioSynth.Room(Ambience.Prehistory));
            CollectionAssert.AreEqual(AudioSynth.Loop(MusicState.Exploring), AudioSynth.Loop(MusicState.Exploring));
        }
    }
}
