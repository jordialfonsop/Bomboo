using System;
using System.IO;
using Bomboo.Core;
using UnityEditor;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Saves the game's music and room sounds (<see cref="AudioSynth"/>) as WAV files in Builds/Sounds, to listen to
    /// on the laptop. Loops are saved twice over so the seam can be heard. Batch: -executeMethod
    /// Bomboo.EditorTools.SoundPreviews.Export
    /// </summary>
    public static class SoundPreviews
    {
        [MenuItem("Bomboo/Export Sound Previews")]
        public static void Export()
        {
            var dir = Path.Combine(Path.GetDirectoryName(Application.dataPath)!, "Builds", "Sounds");
            Directory.CreateDirectory(dir);
            Save(dir, "1_music_lobby", AudioSynth.Loop(MusicState.Lobby), 2);
            Save(dir, "2_music_exploring", AudioSynth.Loop(MusicState.Exploring), 2);
            Save(dir, "3_music_last_minute", AudioSynth.Loop(MusicState.Hurry), 2);
            Save(dir, "4_ending_defused", AudioSynth.Ending(MusicState.Defused), 1);
            Save(dir, "5_ending_exploded", AudioSynth.Ending(MusicState.Exploded), 1);
            foreach (Ambience room in Enum.GetValues(typeof(Ambience)))
                Save(dir, $"6_room_{room}", AudioSynth.Room(room), 2);
            Debug.Log($"[Bomboo] Sound previews written to {dir}");
            if (!Application.isBatchMode) EditorUtility.RevealInFinder(dir);
        }

        static void Save(string dir, string name, float[] samples, int repeats)
        {
            using var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".wav")));
            int n = samples.Length * repeats, rate = AudioSynth.Rate;
            w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(n * 2);
            for (int r = 0; r < repeats; r++)
                foreach (var v in samples) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
