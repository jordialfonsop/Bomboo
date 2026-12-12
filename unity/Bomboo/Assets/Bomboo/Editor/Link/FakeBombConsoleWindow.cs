using System.Linq;
using Bomboo.Net;
using UnityEditor;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Plays the Defuser and the operator in the Editor: the fake bomb console's LCD, buttons and knob, the
    /// cables, and the bridge's operator commands. Arrow keys press the buttons and [ ] turn the knob while
    /// this window has focus.
    /// </summary>
    public sealed class FakeBombConsoleWindow : EditorWindow
    {
        const string UseFakeKey = "Bomboo.UseFakeBridge";
        const string MenuUse = "Bomboo/Link/Use Fake Bridge in Play Mode";
        Vector2 _scroll;
        GUIStyle _lcdStyle;

        /// <summary>In Play Mode the Editor uses the fake bridge, unless switched off (to test with the real laptop bridge).</summary>
        [InitializeOnLoadMethod]
        static void Install()
        {
            BombLinkHost.TransportOverride = EditorPrefs.GetBool(UseFakeKey, true) ? () => new FakeBridge() : null;
        }

        [MenuItem(MenuUse)]
        static void ToggleUseFake()
        {
            EditorPrefs.SetBool(UseFakeKey, !EditorPrefs.GetBool(UseFakeKey, true));
            Install();
        }

        [MenuItem(MenuUse, true)]
        static bool ToggleUseFakeValidate()
        {
            Menu.SetChecked(MenuUse, EditorPrefs.GetBool(UseFakeKey, true));
            return true;
        }

        [MenuItem("Bomboo/Link/Fake Bomb Console")]
        static void Open() => GetWindow<FakeBombConsoleWindow>("Bomb Console");

        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            var fake = FakeBridge.Active;
            var link = BombLink.Current;
            if (fake == null)
            {
                EditorGUILayout.HelpBox(!EditorPrefs.GetBool(UseFakeKey, true)
                    ? "The fake bridge is off: Play Mode connects to the real laptop bridge (Bomboo → Link → Use Fake Bridge)."
                    : "Enter Play Mode in a scene with a BombLinkHost to use the fake bomb console.", MessageType.Info);
                if (link != null) EditorGUILayout.LabelField("Link", $"{link.State}  {link.TransportStatus}");
                return;
            }

            HandleKeys(fake);

            // Status
            EditorGUILayout.LabelField("Link", link == null ? "-" : link.State.ToString(), EditorStyles.boldLabel);
            if (link != null)
                foreach (var w in link.Warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);

            // LCD
            var rows = fake.LcdRows();
            var bl = fake.Backlight;
            var old = GUI.backgroundColor;
            GUI.backgroundColor = new Color32((byte)Mathf.Max(bl[0], 40), (byte)Mathf.Max(bl[1], 40), (byte)Mathf.Max(bl[2], 40), 255);
            if (_lcdStyle == null)
                _lcdStyle = new GUIStyle(EditorStyles.helpBox) { font = Font.CreateDynamicFontFromOSFont("Consolas", 16), fontSize = 16 };
            GUILayout.Box($"{rows[0]}\n{rows[1]}", _lcdStyle, GUILayout.ExpandWidth(true));
            GUI.backgroundColor = old;
            EditorGUILayout.LabelField("Backlight", $"{bl[0]}, {bl[1]}, {bl[2]}");
            EditorGUILayout.LabelField("Strip", fake.Strip);
            if (fake.LastSound != null) EditorGUILayout.LabelField("Last sound", fake.LastSound);

            // Inputs
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Defuser (arrow keys, [ ])", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("▲", GUILayout.Width(40))) fake.Press(BombButton.Up);
                GUILayout.FlexibleSpace();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("◀", GUILayout.Width(40))) fake.Press(BombButton.Left);
                if (GUILayout.Button("▼", GUILayout.Width(40))) fake.Press(BombButton.Down);
                if (GUILayout.Button("▶", GUILayout.Width(40))) fake.Press(BombButton.Right);
                GUILayout.FlexibleSpace();
            }
            var knob = EditorGUILayout.IntSlider("Knob A0 (digit)", fake.Knob, 0, 1023);
            if (knob != fake.Knob) fake.SetControl(0, knob);
            var slot = EditorGUILayout.IntSlider("Knob A1 (slot)", fake.SlotKnob, 0, 1023);
            if (slot != fake.SlotKnob) fake.SetControl(1, slot);
            var pot = EditorGUILayout.IntSlider("Potentiometer A2 (answer)", fake.Pot, 0, 1023);
            if (pot != fake.Pot) fake.SetControl(2, pot);

            // Cables and profile
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Cables", EditorStyles.boldLabel);
            fake.SetLaptopConnected(EditorGUILayout.Toggle("Laptop bridge connected", fake.LaptopConnected));
            fake.SetConsolePlugged(EditorGUILayout.Toggle("Bomb console plugged in", fake.ConsolePlugged));
            bool today = fake.Profile == FakeBridge.TodaysBoard;
            bool newToday = EditorGUILayout.Toggle(new GUIContent("Today's board", "2 buttons, no LED strip: try the exhibits' fallbacks. Takes effect on the next replug."), today);
            if (newToday != today) fake.Profile = newToday ? FakeBridge.TodaysBoard : FakeBridge.FullProfile;

            // Operator
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Operator (bridge console)", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Skip")) fake.Operator("OP,SKIP");
                if (GUILayout.Button("+60 s")) fake.Operator("OP,TIME,+60");
                if (GUILayout.Button("−60 s")) fake.Operator("OP,TIME,-60");
                if (GUILayout.Button("Pause")) fake.Operator("OP,PAUSE");
                if (GUILayout.Button("Resume")) fake.Operator("OP,RESUME");
                if (GUILayout.Button("Restart")) fake.Operator("OP,RESTART");
            }

            // What the game sent
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Sent by the game", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(80));
            foreach (var line in fake.Sent.Reverse().Take(40)) EditorGUILayout.LabelField(line);
            EditorGUILayout.EndScrollView();
        }

        void HandleKeys(FakeBridge fake)
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown) return;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: fake.Press(BombButton.Up); break;
                case KeyCode.LeftArrow: fake.Press(BombButton.Left); break;
                case KeyCode.RightArrow: fake.Press(BombButton.Right); break;
                case KeyCode.DownArrow: fake.Press(BombButton.Down); break;
                case KeyCode.LeftBracket: fake.SetKnob(fake.Knob - 64); break;
                case KeyCode.RightBracket: fake.SetKnob(fake.Knob + 64); break;
                default: return;
            }
            e.Use();
        }
    }
}
