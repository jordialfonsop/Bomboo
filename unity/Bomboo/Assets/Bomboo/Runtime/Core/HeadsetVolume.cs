using UnityEngine;

namespace Bomboo.Core
{
    /// <summary>
    /// The headset's master volume for everything Bomboo plays (music, ambience, feedback), 0–100 %. Set from the
    /// laptop (Bomboo Control's slider, OP,VOL,n) and kept between sessions. Quiet by default: the game is played
    /// in a real room.
    /// </summary>
    public static class HeadsetVolume
    {
        const string Key = "bomboo.volume";
        public const int Default = 50;

        public static int Percent { get; private set; } = -1;

        /// <summary>Reads the saved volume and applies it (once, at start).</summary>
        public static void Load()
        {
            if (Percent >= 0) return;
            Apply(PlayerPrefs.GetInt(Key, Default), save: false);
        }

        public static void Set(int percent) => Apply(percent, save: true);

        static void Apply(int percent, bool save)
        {
            Percent = Mathf.Clamp(percent, 0, 100);
            AudioListener.volume = Percent / 100f;
            if (save) { PlayerPrefs.SetInt(Key, Percent); PlayerPrefs.Save(); }
            Debug.Log($"[Bomboo] Sound: headset volume {Percent} %");
        }
    }
}
