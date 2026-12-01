using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // The VR keyboard: a slab of Daggerfall stone (MAIN02I0.IMG, the bar's background, from the
    // player's game files) with stone keys labelled in the game's yellow pixel font. It shows below
    // the UI panel while the open window has a text box (save name, character name, the input boxes
    // for finding a place, naming a spell or an amount), placed by PanelGrab.KeyboardPose.
    //
    // A WorldMenu with BothHands: either fingertip types (grip held, the pointing gesture), and the
    // dominant laser clicks with the trigger. With 3D menus on the keys are blocks a fingertip pushes
    // down; they type when they bottom out. Keys go into DFU through VRKeyboardInput.
    public class StoneKeyboard : WorldMenu
    {
        public static StoneKeyboard Instance { get; private set; }

        // Panel units per Daggerfall pixel, and metres per unit: 0.8 mm per pixel, about 41 x 17 cm
        const float U = 4f;
        const float Scale = 0.0002f;
        const string StoneImg = "MAIN02I0.IMG";

        // In Daggerfall pixels: a key is 36 high, a key unit 40 wide with its gap
        const float KeySize = 36f, Gap = 4f, Pitch = KeySize + Gap, Margin = 6f;
        const float Columns = 12.5f;
        const int Rows = 5;
        const float Width = Columns * Pitch - Gap + 2 * Margin;
        const float Height = Rows * Pitch - Gap + 2 * Margin;
        const float SlabDepth = 0.01f;

        // Label, key name for VRKeyboardInput, width in key units; a null label is a gap of that width
        struct KeyDef
        {
            public string label, key;
            public float width;
            public KeyDef(string label, string key, float width = 1f) { this.label = label; this.key = key; this.width = width; }
        }

        static readonly KeyDef[][] Keys =
        {
            new[] { K("1", "D1"), K("2", "D2"), K("3", "D3"), K("4", "D4"), K("5", "D5"), K("6", "D6"), K("7", "D7"), K("8", "D8"), K("9", "D9"), K("0", "D0"), K("-", "Minus"), K("Back", "Back", 1.5f) },
            new[] { Indent(0.25f), K("Q"), K("W"), K("E"), K("R"), K("T"), K("Y"), K("U"), K("I"), K("O"), K("P"), K("'", "Quote"), K("Del", "Delete", 1.25f) },
            new[] { Indent(0.5f), K("A"), K("S"), K("D"), K("F"), K("G"), K("H"), K("J"), K("K"), K("L"), K("Enter", "Enter", 3f) },
            new[] { K("Shift", null, 1.5f), K("Z"), K("X"), K("C"), K("V"), K("B"), K("N"), K("M"), K(",", "Comma"), K(".", "Period") },
            new[] { Indent(2.25f), K("<", "Left"), K("Space", "Space", 6f), K(">", "Right") },
        };

        static KeyDef K(string label, string key = null, float width = 1f) { return new KeyDef(label, key ?? (label.Length == 1 ? label : null), width); }
        static KeyDef Indent(float width) { return new KeyDef(null, null, width); }

        // The next letter is typed in capitals (one letter, like a phone keyboard's shift)
        bool shift;

        public static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("StoneKeyboard");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<StoneKeyboard>();
        }

        protected override bool BothHands { get { return true; } }

        void Awake()
        {
            // Pivot at the top edge's centre, which KeyboardPose places
            BuildPanel(Scale, new Vector2(0.5f, 1f), Color.clear);
            panel.sizeDelta = new Vector2(Width * U, Height * U);
            Texture2D stone = DFArt.Img(StoneImg);

            RectTransform page = AddPage("Keys");
            slab = AddPicture<Block3D>(page, stone, new Color(0.45f, 0.43f, 0.4f, 1f));
            Stretch(slab.rectTransform);
            AddFrame(slab.rectTransform, new Color(0f, 0f, 0f, 0.6f), U * 1.5f);

            int index = 0;
            for (int row = 0; row < Keys.Length; row++)
            {
                float x = Margin;
                float y = Margin + (Rows - 1 - row) * Pitch;
                foreach (KeyDef def in Keys[row])
                {
                    float width = def.width * Pitch - Gap;
                    if (def.label != null)
                        AddKey(page, def, stone, index++, x, y, width);
                    x += def.width * Pitch;
                }
            }
            SetShown(false);
        }

        Block3D slab;

        void AddKey(RectTransform page, KeyDef def, Texture2D stone, int index, float x, float y, float width)
        {
            string key = def.key;
            bool isShift = def.label == "Shift";
            System.Action onClick = isShift ? (System.Action)(() => shift = !shift) : () => Type(key);
            Entry entry = AddTile(page, def.label, stone, StonePatch(stone, index, width), onClick,
                isActive: isShift ? () => shift : (System.Func<bool>)null, keepOpen: true);
            Layout(entry.rect, x * U, y * U, width * U, KeySize * U);
            // A dark bevel round the stone, then the label
            GameObject edge = AddFrame(entry.art.rectTransform, new Color(0f, 0f, 0f, 0.55f), U);
            edge.transform.SetAsLastSibling();
            AddLabel(entry.art.rectTransform, def.label, width - 6f, KeySize - 8f, U, 2f);
        }

        // Plain stone inside the picture's frame (it has a light border and scroll arrows on the left)
        static readonly Rect StoneInterior = new Rect(15, 5, 170, 35);

        // A different patch of plain stone for each key, so they don't all look stamped from one
        static Rect StonePatch(Texture2D stone, int index, float width)
        {
            if (stone == null) return new Rect(0, 0, 1, 1);
            Rect area = Rect.MinMaxRect(Mathf.Min(StoneInterior.xMin, stone.width - 1), Mathf.Min(StoneInterior.yMin, stone.height - 1),
                Mathf.Min(StoneInterior.xMax, stone.width), Mathf.Min(StoneInterior.yMax, stone.height));
            float w = Mathf.Min(width, area.width), h = Mathf.Min(KeySize, area.height);
            float x = area.x + (index * 37) % Mathf.Max(1f, area.width - w);
            float y = area.y + (index * 7) % Mathf.Max(1f, area.height - h);
            return DFArt.UV(stone, new Rect(Mathf.Floor(x), Mathf.Floor(y), Mathf.Floor(w), Mathf.Floor(h)));
        }

        void Type(string key)
        {
            if (key == null) return;
            if (!VRKeyboardInput.Enqueue(key, shift))
                Plugin.LoggerInstance.LogWarning("Keyboard: unknown key " + key);
            else if (key.Length == 1 && char.IsLetter(key[0]))
                shift = false;
        }

        // Called every frame by WorldMenuDriver (this object is inactive while hidden)
        internal void Tick(bool windowOpen)
        {
            PanelGrab grab = PanelGrab.Instance;
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;
            bool show = windowOpen && grab != null && WantsText() && grab.KeyboardPose(out position, out rotation);
            SetShown(show);
            if (!show)
            {
                shift = false;
                return;
            }
            transform.SetPositionAndRotation(position, rotation);
            slab.Depth = Panel3D.On ? SlabDepth / Scale : 0f;
            UpdateButtons();
        }

        // The top window has a text box to type into
        static bool WantsText()
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            UserInterfaceWindow window = ui != null && ui.UserInterfaceManager != null ? ui.UserInterfaceManager.TopWindow as UserInterfaceWindow : null;
            return window != null && window.ParentPanel != null && HasTextBox(window.ParentPanel);
        }

        static bool HasTextBox(Panel panel)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled) continue;
                if (child is TextBox) return true;
                Panel inner = child as Panel;
                if (inner != null && HasTextBox(inner)) return true;
            }
            return false;
        }
    }
}
