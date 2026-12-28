using System;
using System.Collections.Generic;
using System.Reflection;
using DaggerfallConnect.FallExe;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Utility;
using HarmonyLib;

namespace DFUVR
{
    // What DFU's potion maker holds, for the cauldron (PotionCauldron): which ingredients the player has, what's in the pot,
    // the recipes. Everything done with them goes through the window's own methods, so what can be mixed, what comes of it
    // and what's used up stay DFU's (and a mod's that changes them).
    class PotionState
    {
        public const int Most = 8;

        // An ingredient, by its item template
        public class Kind
        {
            public int id, order;
            public string name;
            // (made as it's first shown)
            public Func<CauldronModel.Art> picture;
            CauldronModel.Art art;
            public CauldronModel.Art Art { get { return art ?? (art = picture()); } }
            // How many aren't in the pot, how many are, and how many of the first are in a hand or in the air (PotionCauldron)
            public int count, inPot, away;
            public int Left { get { return count - away; } }
        }

        static readonly Type maker = typeof(DaggerfallPotionMakerWindow);
        static readonly FieldInfo listField = AccessTools.Field(maker, "ingredientsList"), potField = AccessTools.Field(maker, "cauldron"), recipesField = AccessTools.Field(maker, "recipes");
        static readonly MethodInfo add = AccessTools.Method(maker, "AddToCauldron"), remove = AccessTools.Method(maker, "RemoveFromCauldron"), mix = AccessTools.Method(maker, "MixCauldron");

        public DaggerfallPotionMakerWindow window;
        List<DaggerfallUnityItem> list;
        public List<DaggerfallUnityItem> pot = new List<DaggerfallUnityItem>();
        public List<PotionRecipe> recipes = new List<PotionRecipe>();
        readonly Dictionary<int, Kind> kinds = new Dictionary<int, Kind>();
        // Those the player has any of, in or out of the pot, in the shelves' order
        public readonly List<Kind> shelf = new List<Kind>();
        // Changes with what's in the pot, with what's on the shelves, and with the recipes
        public int potHash, shelfHash, recipesHash;
        // The recipe the pot's contents make, of those the player has
        public PotionRecipe ready;

        public void Read(DaggerfallPotionMakerWindow of)
        {
            window = of;
            list = (List<DaggerfallUnityItem>)listField.GetValue(of);
            pot = (List<DaggerfallUnityItem>)potField.GetValue(of);
            recipes = (List<PotionRecipe>)recipesField.GetValue(of);
            foreach (Kind k in kinds.Values) k.count = k.inPot = 0;
            foreach (DaggerfallUnityItem item in list) KindOf(item).count += Math.Max(1, item.stackCount);
            unchecked
            {
                int hash = 17;
                foreach (DaggerfallUnityItem item in pot)
                {
                    KindOf(item).inPot++;
                    hash = hash * 31 + item.TemplateIndex;
                }
                bool changed = hash != potHash;
                potHash = hash;
                hash = 17;
                foreach (PotionRecipe r in recipes) hash = hash * 31 + r.GetHashCode();
                if (hash != recipesHash || changed)
                {
                    recipesHash = hash;
                    ready = pot.Count > 0 ? recipes.Find(r => r.GetHashCode() == Key()) : null;
                }
                hash = 17;
                foreach (Kind k in kinds.Values)
                    if (k.count + k.inPot > 0) hash += (k.id + 1) * 7919;
                if (hash != shelfHash)
                {
                    shelfHash = hash;
                    shelf.Clear();
                    foreach (Kind k in kinds.Values)
                        if (k.count + k.inPot > 0) shelf.Add(k);
                    shelf.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.id.CompareTo(b.id));
                }
            }
        }

        // Gems, plants, what's left of creatures, metals: DFU's groups
        public Kind KindOf(DaggerfallUnityItem item)
        {
            Kind k;
            if (kinds.TryGetValue(item.TemplateIndex, out k)) return k;
            k = new Kind { id = item.TemplateIndex, order = (int)item.ItemGroup, name = item.ItemName };
            k.picture = () => CauldronModel.Picture(item.WorldTextureArchive, item.WorldTextureRecord, 0, () => DaggerfallUnity.Instance.ItemHelper.GetInventoryImage(item).texture);
            kinds[k.id] = k;
            return k;
        }

        // One a recipe asks for, which the player may not have
        public Kind KindOf(int id)
        {
            Kind k;
            if (kinds.TryGetValue(id, out k)) return k;
            ItemTemplate t = DaggerfallUnity.Instance.ItemHelper.GetItemTemplate(id);
            k = new Kind { id = id, order = 1000, name = t.name };
            try { k.name = TextManager.Instance.GetLocalizedItemName(id, t.name); }
            catch (Exception) { }
            k.picture = () => CauldronModel.Picture(t.worldTextureArchive, t.worldTextureRecord);
            foreach (ItemGroups group in new[] { ItemGroups.Gems, ItemGroups.PlantIngredients1, ItemGroups.PlantIngredients2, ItemGroups.CreatureIngredients1, ItemGroups.CreatureIngredients2, ItemGroups.CreatureIngredients3, ItemGroups.MiscellaneousIngredients1, ItemGroups.MetalIngredients, ItemGroups.MiscellaneousIngredients2 })
                foreach (object value in DaggerfallUnity.Instance.ItemHelper.GetEnumArray(group))
                    if (Convert.ToInt32(value) == id && k.order == 1000) k.order = (int)group;
            kinds[id] = k;
            return k;
        }

        int Key()
        {
            var ids = new List<int>();
            foreach (DaggerfallUnityItem item in pot) ids.Add(item.TemplateIndex);
            return new PotionRecipe(ids).GetHashCode();
        }

        public static int[] Needs(PotionRecipe recipe)
        {
            if (recipe == null || recipe.Ingredients == null) return new int[0];
            return Array.ConvertAll(recipe.Ingredients, i => i.id);
        }

        // ---- Doing things ----

        // One of a kind into the pot: the item it is there; null: there's none, or no room
        public DaggerfallUnityItem PutIn(Kind kind)
        {
            DaggerfallUnityItem item = list.Find(i => i.TemplateIndex == kind.id);
            int before = pot.Count;
            if (item == null || before >= Most) return null;
            Do(add, item);
            return pot.Count > before ? pot[pot.Count - 1] : null;
        }

        public void TakeOut(DaggerfallUnityItem item)
        {
            if (pot.Contains(item)) Do(remove, item);
        }

        // DFU lays both of its item lists out anew each time, pictures and all, which takes longer than a frame has: they
        // aren't seen under the cauldron, so that waits until they are (ShowLists)
        void Do(MethodInfo what, params object[] with)
        {
            Unseen = true;
            try { what.Invoke(window, with); }
            finally { Unseen = false; }
            stale = true;
        }

        public static bool Unseen;
        bool stale;
        static readonly FieldInfo[] scrollers = { AccessTools.Field(maker, "ingredientsListScroller"), AccessTools.Field(maker, "cauldronListScroller") };

        // DFU's window is shown again itself
        public void ShowLists()
        {
            if (!stale || window == null) return;
            stale = false;
            foreach (FieldInfo f in scrollers)
            {
                var scroller = f.GetValue(window) as ItemListScroller;
                if (scroller != null) scroller.Items = scroller.Items;
            }
        }

        // Mixes what's in the pot. The recipe it was; null: it made nothing. Either way it's used up
        public PotionRecipe Mix(out string made)
        {
            made = "";
            PotionRecipe recipe = GameManager.Instance.EntityEffectBroker.GetPotionRecipe(Key());
            int key = recipe != null ? recipe.GetHashCode() : 0;
            Quiet = true;
            try { Do(mix); }
            finally { Quiet = false; }
            if (recipe == null) return null;
            made = recipe.DisplayName;
            try { made = ItemBuilder.CreatePotion(key).LongName; }
            catch (Exception) { }
            return recipe;
        }

        // DFU's messages for what the cauldron shows itself aren't
        public static bool Quiet;
    }

    [HarmonyPatch(typeof(ItemListScroller), "UpdateItemsDisplay")]
    class PotionListsPatch
    {
        static bool Prefix() { return !PotionState.Unseen; }
    }

    [HarmonyPatch(typeof(DaggerfallUI), "MessageBox", typeof(string), typeof(bool), typeof(IMacroContextProvider))]
    class PotionMessagePatch
    {
        static bool Prefix(ref DaggerfallMessageBox __result)
        {
            if (!PotionState.Quiet) return true;
            __result = null;
            return false;
        }
    }
}
