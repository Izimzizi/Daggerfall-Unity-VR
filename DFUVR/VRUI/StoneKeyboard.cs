using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.UserInterface;
using UnityEngine;

namespace DFUVR
{
    // The VR keyboard: a block of plain stone (StoneBlock, in the colours of MAIN02I0.IMG from the
    // player's game files) with stone keys labelled in the game's yellow pixel font. It shows below
    // the UI panel while the open window has a text box (save name, character name, the input boxes
    // for finding a place, naming a spell or an amount), placed by PanelGrab.KeyboardPose. A text box
    // that only takes numbers (TextBox.Numeric: the gold to drop, days to rest) gets a numpad instead,
    // with a minus key for NumericMode.Integer and a decimal point for Float.
    //
    // A WorldMenu with BothHands: either fingertip types (the hand points on its own near the keys,
    // AutoPoint, or with grip held), and the
    // dominant laser clicks with the trigger. With 3D menus on the keys are blocks a fingertip pushes
    // down; they type when they bottom out. Keys go into DFU through VRKeyboardInput.
    public class StoneKeyboard : WorldMenu
    {
        public static StoneKeyboard Instance { get; private set; }

        // Panel units per Daggerfall pixel, and metres per unit: 0.8 mm per pixel, about 41 x 17 cm
        const float U = 4f;
        const float Scale = 0.0002f;
        const string StoneImg = "MAIN02I0.IMG";

        // In Daggerfall pixels: a key is 36 high, a key unit 44 wide with its gap (room for the wells'
        // chamfers between keys with 3D menus)
        const float KeySize = 36f, Gap = 8f, Pitch = KeySize + Gap, Margin = 6f;
        const float Columns = 12.5f, PadColumns = 4f;
        const int Rows = 5, PadRows = 4;
        const float FlatDepth = 0.002f;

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

        static readonly KeyDef[][] PadKeys =
        {
            new[] { K("7", "D7"), K("8", "D8"), K("9", "D9"), K("Back", "Back") },
            new[] { K("4", "D4"), K("5", "D5"), K("6", "D6"), K("Del", "Delete") },
            new[] { K("1", "D1"), K("2", "D2"), K("3", "D3"), K("-", "Minus") },
            new[] { K("0", "D0"), K(".", "Period"), K("Enter", "Enter", 2f) },
        };

        static KeyDef K(string label, string key = null, float width = 1f) { return new KeyDef(label, key ?? (label.Length == 1 ? label : null), width); }
        static KeyDef Indent(float width) { return new KeyDef(null, null, width); }

        // The next letter is typed in capitals (one letter, like a phone keyboard's shift)
        bool shift;
        // It's up for a spell's name (SpellName)
        bool named;

        public static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("StoneKeyboard");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<StoneKeyboard>();
        }

        protected override bool BothHands { get { return true; } }
        // A hand near the keys points on its own, no grip needed to type
        protected override bool AutoPoint { get { return true; } }

        static float SizeOf(float columns) { return columns * Pitch - Gap + 2 * Margin; }
        static float SizeOf(int rows) { return rows * Pitch - Gap + 2 * Margin; }

        StoneBlock block;
        Block3D slab;
        readonly System.Collections.Generic.List<GameObject> bevels = new System.Collections.Generic.List<GameObject>();
        RectTransform keysPage, padPage;
        GameObject minusKey, periodKey;
        // Which keys show: null until first shown, then false for the full keyboard, true for the numpad
        bool? numpad;

        void Awake()
        {
            // Pivot at the top edge's centre, which KeyboardPose places
            BuildPanel(Scale, new Vector2(0.5f, 1f), Color.clear);
            Texture2D stone = DFArt.Img(StoneImg);

            RectTransform back = AddPage("Back");
            // Plain stone, the same continuous stone as the block's back, one stone pixel per Daggerfall pixel
            Texture2D face = DFArt.StoneSlab(StoneBlock.TextureWidth, StoneBlock.TextureHeight, StoneBlock.BackBrightness);
            slab = AddPicture<Block3D>(back, face, Color.white);
            Stretch(slab.rectTransform);
            block = StoneBlock.Create(panel, U, Surface3D.Land / Scale);
            AddFrame(slab.rectTransform, new Color(0f, 0f, 0f, 0.6f), U * 1.5f);

            int index = 0;
            keysPage = AddPage("Keys");
            AddKeys(keysPage, Keys, Rows, stone, ref index);
            padPage = AddPage("Numpad");
            AddKeys(padPage, PadKeys, PadRows, stone, ref index);
            SetSize(false);
            SetShown(false);
        }

        void AddKeys(RectTransform page, KeyDef[][] keys, int rows, Texture2D stone, ref int index)
        {
            for (int row = 0; row < keys.Length; row++)
            {
                float x = Margin;
                float y = Margin + (rows - 1 - row) * Pitch;
                foreach (KeyDef def in keys[row])
                {
                    float width = def.width * Pitch - Gap;
                    if (def.label != null)
                    {
                        GameObject key = AddKey(page, def, stone, index++, x, y, width);
                        if (page == padPage && def.key == "Minus") minusKey = key;
                        if (page == padPage && def.key == "Period") periodKey = key;
                    }
                    x += def.width * Pitch;
                }
            }
        }

        // Shows the full keyboard or the numpad, and sizes the panel and its stone to it
        void SetSize(bool pad)
        {
            if (numpad == pad) return;
            numpad = pad;
            keysPage.gameObject.SetActive(!pad);
            padPage.gameObject.SetActive(pad);
            float width = pad ? SizeOf(PadColumns) : SizeOf(Columns);
            float height = pad ? SizeOf(PadRows) : SizeOf(Rows);
            panel.sizeDelta = new Vector2(width * U, height * U);
            slab.uvRect = new Rect(0.5f - width / 2f / StoneBlock.TextureWidth, 0.5f - height / 2f / StoneBlock.TextureHeight,
                width / StoneBlock.TextureWidth, height / StoneBlock.TextureHeight);
        }

        GameObject AddKey(RectTransform page, KeyDef def, Texture2D stone, int index, float x, float y, float width)
        {
            string key = def.key;
            bool isShift = def.label == "Shift";
            System.Action onClick = isShift ? (System.Action)(() => shift = !shift) : () => Type(key);
            Entry entry = AddTile(page, def.label, stone, DFArt.StonePatch(stone, index, width, KeySize), onClick,
                isActive: isShift ? () => shift : (System.Func<bool>)null, keepOpen: true);
            Layout(entry.rect, x * U, y * U, width * U, KeySize * U);
            entry.block.SolidSides = true;
            // Back, Del and the arrows go on while held, like a real keyboard's
            entry.repeat = key == "Back" || key == "Delete" || key == "Left" || key == "Right";
            // A dark bevel round the stone (flat; in 3D the chamfer does that), then the label
            GameObject edge = AddFrame(entry.art.rectTransform, new Color(0f, 0f, 0f, 0.55f), U);
            edge.transform.SetAsLastSibling();
            bevels.Add(edge);
            AddLabel(entry.art.rectTransform, def.label, width - 6f, KeySize - 8f, U, 2f);
            return entry.rect.gameObject;
        }

        void Type(string key)
        {
            if (key == null) return;
            if (SpellName.On)
            {
                SpellName.Shift = shift;
                SpellName.Type(key);
                shift = SpellName.Shift;
                return;
            }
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
            TextBox textBox = windowOpen ? FocusedTextBox() : null;
            // (or for the spell's name, typed on the spell maker's tablet itself; the altar has letters of its own)
            bool naming = textBox == null && windowOpen && SpellName.On && !SpellAltar.ReplacesPanel;
            bool show = (textBox != null || naming) && grab != null && grab.KeyboardPose(out position, out rotation);
            SetShown(show);
            if (!show)
            {
                shift = named = false;
                return;
            }
            if (naming && !named) shift = SpellName.Shift;
            named = naming;
            SetSize(textBox != null && textBox.Numeric);
            if (textBox != null && textBox.Numeric)
            {
                bool minus = textBox.NumericMode != NumericMode.Natural;
                bool point = textBox.NumericMode == NumericMode.Float;
                if (minusKey != null && minusKey.activeSelf != minus) minusKey.SetActive(minus);
                if (periodKey != null && periodKey.activeSelf != point) periodKey.SetActive(point);
            }
            transform.SetPositionAndRotation(position, rotation);
            UpdateSurface(block, Surface3D.SlabDepth, FlatDepth);
            foreach (GameObject bevel in bevels)
                if (bevel.activeSelf == Panel3D.On) bevel.SetActive(!Panel3D.On);
            UpdateButtons();
        }

        // The top window's text box to type into (the one with focus if it has several), or null
        static TextBox FocusedTextBox()
        {
            DaggerfallUI ui = VRUIInput.TrackedUI;
            UserInterfaceWindow window = ui != null && ui.UserInterfaceManager != null ? ui.UserInterfaceManager.TopWindow as UserInterfaceWindow : null;
            if (window == null || window.ParentPanel == null) return null;
            TextBox first = null;
            TextBox focused = FindTextBox(window.ParentPanel, ref first);
            return focused ?? first;
        }

        static TextBox FindTextBox(Panel panel, ref TextBox first)
        {
            foreach (BaseScreenComponent child in panel.Components)
            {
                if (child == null || !child.Enabled) continue;
                TextBox box = child as TextBox;
                if (box != null)
                {
                    if (box.HasFocus()) return box;
                    if (first == null) first = box;
                    continue;
                }
                Panel inner = child as Panel;
                if (inner != null)
                {
                    TextBox found = FindTextBox(inner, ref first);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }
}
