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
    /// to add questions; the built-in <see cref="Defaults"/> (over 100) are always in the pool too. Each attempt at
    /// the bridge asks 5 new ones, so they don't repeat until the whole pool has been asked.
    /// </summary>
    [CreateAssetMenu(menuName = "Bomboo/Question Bank", fileName = "QuestionBank")]
    public sealed class QuestionBank : ScriptableObject
    {
        public const int Minimum = 25;
        public List<MaatQuestion> questions = new List<MaatQuestion>();

        /// <summary>The questions without problems (and the defaults if fewer than <see cref="Minimum"/> are left).</summary>
        public IReadOnlyList<MaatQuestion> Usable()
        {
            // The asset's questions plus the built-in ones (a question already in the asset isn't added twice).
            var ok = questions.FindAll(q => q != null && q.Problem() == null);
            var seen = new HashSet<string>(ok.ConvertAll(q => q.text));
            foreach (var q in Defaults) if (seen.Add(q.text)) ok.Add(q);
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
            new MaatQuestion("Which god of the sun sailed across the sky in a boat?", 0, "RA", "SET", "BES"),
            new MaatQuestion("Which god ruled the land of the dead?", 0, "OSIRIS", "HORUS", "SOBEK"),
            new MaatQuestion("Sobek, the Egyptian god, had the head of a…", 0, "CROCODILE", "HIPPO", "RAM"),
            new MaatQuestion("Which young pharaoh's tomb was found full of gold in 1922?", 0, "TUTANKHAMUN", "KHUFU", "AKHENATEN"),
            new MaatQuestion("Mummies were wrapped in strips of…", 0, "LINEN", "LEATHER", "SILK"),
            new MaatQuestion("Which sea lies to the east of Egypt?", 0, "THE RED SEA", "BLACK SEA", "DEAD SEA"),
            new MaatQuestion("Egypt's capital today is…", 0, "CAIRO", "LUXOR", "ALEXANDRIA"),
            new MaatQuestion("Jars that held a mummy's organs are called…", 0, "CANOPIC", "AMPHORA", "URNS"),
            new MaatQuestion("The beetle sacred to the Egyptians was the…", 0, "SCARAB", "LADYBIRD", "STAG BEETLE"),
            new MaatQuestion("Which flooding river made Egypt's fields fertile?", 0, "THE NILE", "THE TIGRIS", "THE INDUS"),
            new MaatQuestion("The Valley of the Kings is full of…", 0, "TOMBS", "TEMPLES", "PALACES"),
            new MaatQuestion("Which queen ruled Egypt and allied with Rome?", 0, "CLEOPATRA", "NEFERTARI", "BOUDICCA"),
            new MaatQuestion("An obelisk is a tall stone…", 0, "PILLAR", "STATUE", "TOMB"),
            new MaatQuestion("The ankh was the Egyptian symbol of…", 0, "LIFE", "DEATH", "WAR"),
            new MaatQuestion("What did Egyptian scribes write with?", 0, "REED PENS", "CHALK", "FEATHERS"),
            new MaatQuestion("Which desert covers most of Egypt?", 0, "THE SAHARA", "THE GOBI", "ATACAMA"),
            new MaatQuestion("Egyptian gods were often shown with heads of…", 0, "ANIMALS", "FLOWERS", "STARS"),
            new MaatQuestion("Which god had the head of a cat?", 0, "BASTET", "ANUBIS", "THOTH"),
            new MaatQuestion("The pyramids at Giza stand near which modern city?", 0, "CAIRO", "ROME", "ATHENS"),
            new MaatQuestion("What shape is the base of the Great Pyramid?", 0, "SQUARE", "TRIANGLE", "CIRCLE"),
            new MaatQuestion("Which dinosaur had plates along its back?", 0, "STEGOSAURUS", "VELOCIRAPTOR", "DIPLODOCUS"),
            new MaatQuestion("Which long-necked dinosaur ate plants?", 0, "DIPLODOCUS", "T. REX", "RAPTOR"),
            new MaatQuestion("Did people live at the same time as T. rex?", 0, "NO", "YES"),
            new MaatQuestion("Fossils are mostly found in which kind of rock?", 0, "SEDIMENTARY", "VOLCANIC", "MARBLE"),
            new MaatQuestion("Which flying reptiles lived with the dinosaurs?", 0, "PTEROSAURS", "BATS", "PARROTS"),
            new MaatQuestion("Which is the fastest land animal?", 0, "CHEETAH", "LION", "HORSE"),
            new MaatQuestion("Which is the tallest land animal?", 0, "GIRAFFE", "ELEPHANT", "CAMEL"),
            new MaatQuestion("A baby kangaroo is called a…", 0, "JOEY", "CUB", "FOAL"),
            new MaatQuestion("Which mammal can truly fly?", 0, "THE BAT", "FLYING FISH", "SQUIRREL"),
            new MaatQuestion("How many hearts does an octopus have?", 0, "THREE", "ONE", "TWO"),
            new MaatQuestion("Which animal is known as the king of the jungle?", 0, "LION", "TIGER", "GORILLA"),
            new MaatQuestion("What do caterpillars turn into?", 0, "BUTTERFLIES", "BEETLES", "BEES"),
            new MaatQuestion("Which animal has black and white stripes?", 0, "ZEBRA", "PANDA", "TAPIR"),
            new MaatQuestion("Which bird is a symbol of peace?", 0, "THE DOVE", "THE CROW", "THE HAWK"),
            new MaatQuestion("Whales breathe through a…", 0, "BLOWHOLE", "GILLS", "BEAK"),
            new MaatQuestion("Which animal changes colour to hide?", 0, "CHAMELEON", "HAMSTER", "OSTRICH"),
            new MaatQuestion("What is a group of wolves called?", 0, "A PACK", "A HERD", "A FLOCK"),
            new MaatQuestion("Which sea creature has eight arms?", 0, "OCTOPUS", "STARFISH", "CRAB"),
            new MaatQuestion("A frog starts life as a…", 0, "TADPOLE", "CHICK", "LARVA"),
            new MaatQuestion("Which ancient sea creature has a spiral shell fossil?", 0, "AMMONITE", "JELLYFISH", "SHARK"),
            new MaatQuestion("Which planet has the biggest rings?", 0, "SATURN", "MARS", "MERCURY"),
            new MaatQuestion("Which planet is the largest?", 0, "JUPITER", "EARTH", "NEPTUNE"),
            new MaatQuestion("Which planet is closest to the Sun?", 0, "MERCURY", "VENUS", "EARTH"),
            new MaatQuestion("What does the Moon go round?", 0, "THE EARTH", "THE SUN", "MARS"),
            new MaatQuestion("Who first walked on the Moon in 1969?", 0, "ARMSTRONG", "GAGARIN", "COLUMBUS"),
            new MaatQuestion("How many days are in a leap year?", 0, "366", "365", "364"),
            new MaatQuestion("What do we call frozen water?", 0, "ICE", "STEAM", "DEW"),
            new MaatQuestion("At what temperature in Celsius does water boil?", 0, "100", "50", "200"),
            new MaatQuestion("Which gas do we need to breathe?", 0, "OXYGEN", "HELIUM", "NITROGEN"),
            new MaatQuestion("What force pulls things down to Earth?", 0, "GRAVITY", "MAGNETISM", "FRICTION"),
            new MaatQuestion("A rainbow has how many colours?", 0, "SEVEN", "FIVE", "NINE"),
            new MaatQuestion("Which is the largest ocean?", 0, "PACIFIC", "ATLANTIC", "INDIAN"),
            new MaatQuestion("Which is the tallest mountain on Earth?", 0, "EVEREST", "KILIMANJARO", "MONT BLANC"),
            new MaatQuestion("Molten rock from a volcano is called…", 0, "LAVA", "QUARTZ", "CLAY"),
            new MaatQuestion("Which continent is the coldest?", 0, "ANTARCTICA", "EUROPE", "AFRICA"),
            new MaatQuestion("Who painted the ceiling of the Sistine Chapel?", 0, "MICHELANGELO", "DA VINCI", "TITIAN"),
            new MaatQuestion("Who painted The Starry Night?", 0, "VAN GOGH", "MONET", "PICASSO"),
            new MaatQuestion("Mixing red and white paint gives…", 0, "PINK", "BROWN", "BLUE"),
            new MaatQuestion("Mixing red and yellow paint gives…", 0, "ORANGE", "GREEN", "GREY"),
            new MaatQuestion("A painting of a person is called a…", 0, "PORTRAIT", "LANDSCAPE", "STILL LIFE"),
            new MaatQuestion("A sculpture of a person on a horse is called…", 0, "EQUESTRIAN", "BUST", "RELIEF"),
            new MaatQuestion("Which artist cut off part of his own ear?", 0, "VAN GOGH", "REMBRANDT", "DALI"),
            new MaatQuestion("The Mona Lisa hangs in which museum?", 0, "THE LOUVRE", "THE PRADO", "THE MET"),
            new MaatQuestion("Which city is home to the leaning tower?", 0, "PISA", "VENICE", "MILAN"),
            new MaatQuestion("The Renaissance began in which country?", 0, "ITALY", "SPAIN", "NORWAY"),
            new MaatQuestion("Which ancient wonder stood at Alexandria?", 0, "LIGHTHOUSE", "COLOSSUS", "GARDENS"),
            new MaatQuestion("Which empire built the Colosseum?", 0, "ROMAN", "GREEK", "PERSIAN"),
            new MaatQuestion("Which people built Machu Picchu?", 0, "THE INCA", "THE MAYA", "THE AZTECS"),
            new MaatQuestion("Who were the Viking raiders from?", 0, "SCANDINAVIA", "ITALY", "EGYPT"),
            new MaatQuestion("Knights in armour lived in the…", 0, "MIDDLE AGES", "STONE AGE", "SPACE AGE"),
            new MaatQuestion("Stonehenge is in which country?", 0, "ENGLAND", "FRANCE", "GREECE"),
            new MaatQuestion("The Great Wall is in which country?", 0, "CHINA", "INDIA", "JAPAN"),
            new MaatQuestion("Early humans made tools from…", 0, "FLINT", "PLASTIC", "STEEL"),
            new MaatQuestion("Cave paintings often show animals like…", 0, "BISON", "PARROTS", "PANDAS"),
            new MaatQuestion("What did early humans learn to make by rubbing sticks?", 0, "FIRE", "GLASS", "BREAD"),
            new MaatQuestion("Which age came after the Stone Age?", 0, "BRONZE AGE", "ICE AGE", "IRON AGE"),
            new MaatQuestion("What do we call a very old object in a museum?", 0, "AN ARTEFACT", "A REPLICA", "A TOY"),
            new MaatQuestion("A museum guide who looks after a collection is a…", 0, "CURATOR", "PILOT", "BAKER"),
            new MaatQuestion("Which shape has three sides?", 0, "TRIANGLE", "SQUARE", "PENTAGON"),
            new MaatQuestion("How many sides does a hexagon have?", 0, "SIX", "FIVE", "EIGHT"),
            new MaatQuestion("What is twelve times twelve?", 0, "144", "124", "112"),
            new MaatQuestion("How many minutes are in an hour?", 0, "60", "100", "30"),
            new MaatQuestion("How many continents are there?", 0, "SEVEN", "FIVE", "NINE"),
            new MaatQuestion("Which instrument has black and white keys?", 0, "PIANO", "VIOLIN", "TRUMPET"),
            new MaatQuestion("What do bees live in?", 0, "A HIVE", "A NEST", "A DEN"),
            new MaatQuestion("Which metal is liquid at room temperature?", 0, "MERCURY", "COPPER", "SILVER"),
            new MaatQuestion("What colour do you get mixing all paint colours?", 0, "BROWN", "WHITE", "PINK"),
            new MaatQuestion("Which bone protects the brain?", 0, "THE SKULL", "THE RIBS", "THE SPINE"),
            new MaatQuestion("How many bones does an adult human have?", 0, "206", "106", "306"),
            new MaatQuestion("Which part of a plant takes in water?", 0, "THE ROOTS", "THE PETALS", "THE SEEDS"),
        };
    }
}
