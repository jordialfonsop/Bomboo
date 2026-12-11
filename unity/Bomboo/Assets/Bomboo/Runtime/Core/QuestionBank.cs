using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bomboo.Core
{
    /// <summary>One Trials of Maat question: the text the Explorer reads aloud, and 2–4 short options for the LCD.</summary>
    [Serializable]
    public sealed class MaatQuestion
    {
        [TextArea] public string text;
        [Tooltip("2–4 options, each at most 12 characters (A–Z, 0–9, spaces, . ' -), so '> OPTION      L' fits the LCD.")]
        public string[] options;
        [Tooltip("Index of the right option.")]
        public int correct;

        public MaatQuestion() { }
        public MaatQuestion(string text, int correct, params string[] options) { this.text = text; this.correct = correct; this.options = options; }

        public const int MaxOptionLength = 12;

        /// <summary>Why this question can't be used, or null if it's fine.</summary>
        public string Problem()
        {
            if (string.IsNullOrWhiteSpace(text)) return "no text";
            if (options == null || options.Length < 2 || options.Length > 4) return "needs 2–4 options";
            if (correct < 0 || correct >= options.Length) return "the right option is out of range";
            foreach (var o in options)
            {
                if (string.IsNullOrEmpty(o) || o.Length > MaxOptionLength) return $"option '{o}' must be 1–{MaxOptionLength} characters";
                foreach (var c in o)
                    if (!(c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == ' ' || c == '.' || c == '\'' || c == '-'))
                        return $"option '{o}': use capitals, digits, spaces and . ' - only";
            }
            return null;
        }
    }

    /// <summary>
    /// The Trials of Maat question bank (GAMEPLAY_PLAN §4.4). Edit the asset (Assets/Bomboo/Data/QuestionBank.asset)
    /// to change the questions; <see cref="Defaults"/> fills a new one. At least 25 are needed, so a run never repeats.
    /// </summary>
    [CreateAssetMenu(menuName = "Bomboo/Question Bank", fileName = "QuestionBank")]
    public sealed class QuestionBank : ScriptableObject
    {
        public const int Minimum = 25;
        public List<MaatQuestion> questions = new List<MaatQuestion>();

        /// <summary>The questions without problems (and the defaults if fewer than <see cref="Minimum"/> are left).</summary>
        public IReadOnlyList<MaatQuestion> Usable()
        {
            var ok = questions.FindAll(q => q != null && q.Problem() == null);
            if (ok.Count >= Minimum) return ok;
            Debug.LogWarning($"[Bomboo] Maat: only {ok.Count} usable questions in the bank (need {Minimum}); using the defaults");
            return Defaults;
        }

        /// <summary>A starter bank, original to Bomboo: museum, ancient Egypt and natural history. Replace freely.</summary>
        public static readonly MaatQuestion[] Defaults =
        {
            new MaatQuestion("Which river flows through Egypt?", 0, "NILE", "AMAZON", "DANUBE"),
            new MaatQuestion("Ancient Egyptians wrote with pictures called…", 0, "HIEROGLYPHS", "RUNES", "CUNEIFORM"),
            new MaatQuestion("Maat was the Egyptian goddess of…", 0, "TRUTH", "WAR", "THE SEA"),
            new MaatQuestion("In the Hall of Judgement, a heart was weighed against…", 0, "A FEATHER", "A STONE", "GOLD"),
            new MaatQuestion("The god Anubis has the head of which animal?", 0, "JACKAL", "CAT", "FALCON", "CROCODILE"),
            new MaatQuestion("The god Horus has the head of which bird?", 0, "FALCON", "OWL", "IBIS"),
            new MaatQuestion("Which god of writing has the head of an ibis?", 0, "THOTH", "RA", "OSIRIS"),
            new MaatQuestion("The Great Pyramid of Giza was built for which pharaoh?", 0, "KHUFU", "RAMESSES II", "CLEOPATRA"),
            new MaatQuestion("Which stone helped scholars read hieroglyphs?", 0, "ROSETTA", "MOONSTONE", "FLINT"),
            new MaatQuestion("What were the kings of ancient Egypt called?", 0, "PHARAOHS", "EMPERORS", "SULTANS"),
            new MaatQuestion("Which organ did embalmers leave inside a mummy?", 0, "THE HEART", "THE BRAIN", "THE LIVER"),
            new MaatQuestion("The Great Sphinx has the body of…", 0, "A LION", "A BULL", "A HORSE"),
            new MaatQuestion("What did Egyptians make paper from?", 0, "PAPYRUS", "BAMBOO", "COTTON"),
            new MaatQuestion("Which animal did Egyptians revere and keep at home?", 0, "THE CAT", "THE WOLF", "THE PIG"),
            new MaatQuestion("Which metal shone like the sun for the Egyptians?", 0, "GOLD", "IRON", "TIN"),
            new MaatQuestion("A pyramid with a square base has how many faces, base included?", 0, "FIVE", "FOUR", "SIX"),
            new MaatQuestion("How many legs does an insect have?", 0, "SIX", "EIGHT", "FOUR"),
            new MaatQuestion("How many legs does a spider have?", 0, "EIGHT", "SIX", "TEN"),
            new MaatQuestion("Which dinosaur had three horns on its face?", 0, "TRICERATOPS", "STEGOSAURUS", "T. REX"),
            new MaatQuestion("What is the largest animal that has ever lived?", 0, "BLUE WHALE", "T. REX", "ELEPHANT"),
            new MaatQuestion("Which of these birds cannot fly?", 0, "PENGUIN", "EAGLE", "SWALLOW"),
            new MaatQuestion("The woolly mammoth was a hairy relative of the…", 0, "ELEPHANT", "RHINO", "BEAR"),
            new MaatQuestion("Which of these is a fossil fuel?", 0, "COAL", "WIND", "SUNLIGHT"),
            new MaatQuestion("Who painted the Mona Lisa?", 0, "LEONARDO", "MICHELANGELO", "RAPHAEL"),
            new MaatQuestion("Mixing blue and yellow paint gives…", 0, "GREEN", "PURPLE", "ORANGE"),
            new MaatQuestion("Which planet is called the Red Planet?", 0, "MARS", "VENUS", "JUPITER"),
            new MaatQuestion("What is the hardest natural material?", 0, "DIAMOND", "GOLD", "GRANITE"),
            new MaatQuestion("What do honeybees make from nectar?", 0, "HONEY", "SILK", "MILK"),
            new MaatQuestion("Which gas do plants take from the air to make food?", 0, "CO2", "HELIUM", "NEON"),
            new MaatQuestion("Which star is closest to the Earth?", 0, "THE SUN", "SIRIUS", "POLARIS"),
            new MaatQuestion("At how many degrees Celsius does water freeze?", 0, "ZERO", "TEN", "HUNDRED"),
        };
    }
}
