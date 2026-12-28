using System;
using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Guilds;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.Formulas;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Save;
using HarmonyLib;

namespace DFUVR
{
    // The Debug pages of the VR settings window: give the player any weapon in any material and equip it, so held
    // weapon models can be checked quickly, and spells, recipes, ingredients and gold for the windows that take them.
    // What's given here is kept track of, each kind on its own, and can be taken away again.
    public static class DebugWeapons
    {
        public static readonly Weapons[] All =
        {
            Weapons.Dagger, Weapons.Tanto, Weapons.Shortsword, Weapons.Wakazashi, Weapons.Broadsword, Weapons.Saber,
            Weapons.Longsword, Weapons.Katana, Weapons.Claymore, Weapons.Dai_Katana, Weapons.Staff, Weapons.Mace,
            Weapons.Flail, Weapons.Warhammer, Weapons.Battle_Axe, Weapons.War_Axe, Weapons.Short_Bow, Weapons.Long_Bow,
        };

        public static readonly Armor[] Shields = { Armor.Buckler, Armor.Round_Shield, Armor.Kite_Shield, Armor.Tower_Shield };

        static readonly WeaponMaterialTypes[] materials = (WeaponMaterialTypes[])Enum.GetValues(typeof(WeaponMaterialTypes));
        static int materialIndex;
        static readonly List<DaggerfallUnityItem> given = new List<DaggerfallUnityItem>();

        public static WeaponMaterialTypes Material { get { return materials[materialIndex]; } }

        // Give into the off hand (DFU's left-hand slot) instead of replacing both hands, to try dual wielding
        public static bool OffHand;

        public static void ToggleHand()
        {
            OffHand = !OffHand;
        }

        public static string Label(Weapons weapon)
        {
            switch (weapon)
            {
                case Weapons.Wakazashi: return "Wakizashi";
                case Weapons.Dai_Katana: return "Dai-katana";
                case Weapons.Battle_Axe: return "Battle Axe";
                case Weapons.War_Axe: return "War Axe";
                case Weapons.Short_Bow: return "Short Bow";
                case Weapons.Long_Bow: return "Long Bow";
                default: return weapon.ToString();
            }
        }

        public static void StepMaterial(int step)
        {
            materialIndex = VRSettingsWindow.Cycle(materialIndex, step, materials.Length);
        }

        // Replaces whatever is in the hands with a new weapon and makes its hand the active one
        public static void Give(Weapons weapon)
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (player == null)
                return;

            DaggerfallUnityItem item = ItemBuilder.CreateWeapon(weapon, Material);
            if (OffHand && player.ItemEquipTable.GetItem(EquipSlots.RightHand) == null)
            {
                VRToast.Show("Give a main-hand weapon first", 2f);
                return;
            }
            player.Items.AddItem(item);
            given.Add(item);

            // DFU puts a one-handed weapon in the first free hand slot: with the right one kept, that's the left
            if (!OffHand)
                player.ItemEquipTable.UnequipItem(EquipSlots.RightHand);
            player.ItemEquipTable.UnequipItem(EquipSlots.LeftHand);
            player.ItemEquipTable.EquipItem(item, true, false);

            // DFU's "bow in left hand" option puts bows in the left slot
            WeaponManager weaponManager = GameManager.Instance.WeaponManager;
            if (weaponManager != null)
                weaponManager.UsingRightHand = player.ItemEquipTable.GetItem(EquipSlots.LeftHand) != item;
            Plugin.LoggerInstance.LogInfo("Debug: gave and equipped " + item.LongName);
            // WeaponManager.UpdateHands sees the change next frame and applies it (ApplyWeaponPatch then builds the model)
        }

        // Gives and equips the next shield (buckler, round, kite, tower) in the off hand
        static int shieldIndex;
        public static void GiveShield()
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (player == null)
                return;
            Armor shield = Shields[shieldIndex];
            shieldIndex = (shieldIndex + 1) % Shields.Length;
            DaggerfallUnityItem item = ItemBuilder.CreateArmor(player.Gender, player.Race, shield, ArmorMaterialTypes.Iron);
            player.Items.AddItem(item);
            given.Add(item);
            player.ItemEquipTable.UnequipItem(EquipSlots.LeftHand);
            player.ItemEquipTable.EquipItem(item, true, false);
            VRToast.Show(item.LongName, 1.5f);
            Plugin.LoggerInstance.LogInfo("Debug: gave and equipped " + item.LongName);
            RefreshHeldWeapon();
        }

        // Gives and equips gauntlets in the next material (leather, chain, then iron to daedric), to check the
        // hands' colour
        static readonly ArmorMaterialTypes[] GauntletMaterials =
        {
            ArmorMaterialTypes.Leather, ArmorMaterialTypes.Chain, ArmorMaterialTypes.Iron, ArmorMaterialTypes.Steel,
            ArmorMaterialTypes.Silver, ArmorMaterialTypes.Elven, ArmorMaterialTypes.Dwarven, ArmorMaterialTypes.Mithril,
            ArmorMaterialTypes.Adamantium, ArmorMaterialTypes.Ebony, ArmorMaterialTypes.Orcish, ArmorMaterialTypes.Daedric,
        };
        static int gauntletIndex;
        public static void GiveGauntlets()
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (player == null)
                return;
            ArmorMaterialTypes material = GauntletMaterials[gauntletIndex];
            gauntletIndex = (gauntletIndex + 1) % GauntletMaterials.Length;
            DaggerfallUnityItem item = ItemBuilder.CreateArmor(player.Gender, player.Race, Armor.Gauntlets, material);
            player.Items.AddItem(item);
            given.Add(item);
            player.ItemEquipTable.UnequipItem(EquipSlots.Gloves);
            player.ItemEquipTable.EquipItem(item, true, false);
            VRToast.Show(item.LongName, 1.5f);
            Plugin.LoggerInstance.LogInfo("Debug: gave and equipped " + item.LongName + " (dye " + item.dyeColor + ")");
        }

        // Writes the game's weapon art to BepInEx/plugins/SpriteWeapons for editing (keeps existing files)
        public static void ExportArt()
        {
            string message = SpriteArt.ExportAll();
            VRToast.Show(message, 4f);
        }

        // Reads edited art again and rebuilds the held weapon
        public static void ReloadArt()
        {
            SpriteWeapon.ClearCache();
            RefreshHeldWeapon();
            VRToast.Show("Pixel art reloaded", 2f);
        }

        static void RefreshHeldWeapon()
        {
            WeaponManager weaponManager = GameManager.Instance != null ? GameManager.Instance.WeaponManager : null;
            if (weaponManager != null)
                CorrectWeaponPatch.Postfix(weaponManager);
        }

        // Spells for testing the spellbook: a random standard spell the player doesn't know yet, and a spellbook if
        // there's none. While CheapSpells is on (it turns on with the first given spell; not saved) every spell
        // costs 1 spell point (SpellCostPatch)
        static readonly List<string> givenSpells = new List<string>();
        public static bool CheapSpells;
        public static void ToggleCheapSpells() { CheapSpells = !CheapSpells; }

        public static void GiveRandomSpell()
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            EntityEffectBroker broker = GameManager.Instance != null ? GameManager.Instance.EntityEffectBroker : null;
            if (player == null || broker == null)
                return;
            var known = new HashSet<string>();
            foreach (EffectBundleSettings spell in player.GetSpells())
                known.Add(spell.Name);
            var candidates = new List<SpellRecord.SpellRecordData>();
            foreach (SpellRecord.SpellRecordData record in broker.StandardSpells)
                if (record != null && !known.Contains(record.spellName))
                    candidates.Add(record);
            if (candidates.Count == 0)
            {
                VRToast.Show("No more spells to give", 2f);
                return;
            }
            SpellRecord.SpellRecordData pick = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            EffectBundleSettings settings;
            if (!broker.ClassicSpellRecordDataToEffectBundleSettings(pick, BundleTypes.Spell, out settings))
            {
                Plugin.LoggerInstance.LogWarning("Debug: couldn't make spell " + pick.spellName);
                return;
            }
            NeedSpellbook(player);
            player.AddSpell(settings);
            givenSpells.Add(settings.Name);
            CheapSpells = true;
            VRToast.Show("Spell: " + settings.Name, 1.5f);
            Plugin.LoggerInstance.LogInfo("Debug: gave spell " + settings.Name);
        }

        // Joins the Mages Guild whatever the character's skills, or leaves it: members can have spells made, for which
        // DFU also wants a spellbook. (It looks at a member's rank again after 28 days, and puts out one without the skills.)
        public static void ToggleMagesGuild()
        {
            PlayerEntity player = PlayerInGame();
            if (player == null) return;
            const FactionFile.GuildGroups Mages = FactionFile.GuildGroups.MagesGuild;
            GuildManager guilds = GameManager.Instance.GuildManager;
            if (guilds.HasJoined(Mages))
            {
                guilds.RemoveMembership(guilds.GetGuild(Mages));
                VRToast.Show("Left the Mages Guild", 2f);
                return;
            }
            guilds.AddMembership(Mages, guilds.JoinGuild(Mages));
            NeedSpellbook(player);
            VRToast.Show("Joined the Mages Guild", 2f);
            Plugin.LoggerInstance.LogInfo("Debug: joined the Mages Guild");
        }

        // The guild's spell maker, wherever the player is
        public static void OpenSpellMaker()
        {
            PlayerEntity player = PlayerInGame();
            if (player == null) return;
            NeedSpellbook(player);
            DaggerfallUI.PostMessage(DaggerfallUIMessages.dfuiOpenSpellMakerWindow);
        }

        public static bool InMagesGuild
        {
            get
            {
                PlayerEntity player = PlayerInGame();
                return player != null && GameManager.Instance.GuildManager.HasJoined(FactionFile.GuildGroups.MagesGuild);
            }
        }

        // For the potion maker: a recipe the player doesn't carry yet, and ingredients
        static readonly List<DaggerfallUnityItem> givenPotionItems = new List<DaggerfallUnityItem>();
        static readonly ItemGroups[] IngredientGroups =
        {
            ItemGroups.PlantIngredients1, ItemGroups.PlantIngredients2, ItemGroups.CreatureIngredients1, ItemGroups.CreatureIngredients2,
            ItemGroups.CreatureIngredients3, ItemGroups.MiscellaneousIngredients1, ItemGroups.MiscellaneousIngredients2, ItemGroups.MetalIngredients,
            ItemGroups.Gems,
        };
        // How many kinds besides those the recipes need, and how many of each
        const int OtherIngredients = 10, OfEachIngredient = 3;
        // A potion recipe among DFU's miscellaneous items (as ItemBuilder.CreateRandomRecipe makes one)
        const int RecipeIndex = 4;

        // Everything the potion maker takes from: the player's bag and wagon
        static IEnumerable<DaggerfallUnityItem> Carried(PlayerEntity player)
        {
            foreach (ItemCollection items in new[] { player.Items, player.WagonItems })
                for (int i = 0; items != null && i < items.Count; i++)
                    yield return items.GetItem(i);
        }

        public static void GiveRecipe()
        {
            PlayerEntity player = PlayerInGame();
            EntityEffectBroker broker = player != null ? GameManager.Instance.EntityEffectBroker : null;
            if (broker == null) return;
            var candidates = new List<int>(broker.GetPotionRecipeKeys());
            foreach (DaggerfallUnityItem item in Carried(player))
                if (item.IsPotionRecipe) candidates.Remove(item.PotionRecipeKey);
            if (candidates.Count == 0)
            {
                VRToast.Show("No more recipes to give", 2f);
                return;
            }
            int key = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            GivePotionItem(player, new DaggerfallUnityItem(ItemGroups.MiscItems, RecipeIndex) { PotionRecipeKey = key });
            string name = broker.GetPotionRecipe(key).DisplayName;
            VRToast.Show("Recipe: " + name, 2f);
            Plugin.LoggerInstance.LogInfo("Debug: gave recipe " + name);
            RefreshWindow();
        }

        // What the recipes the player carries need and the player hasn't got, and some other kinds
        public static void GiveIngredients()
        {
            PlayerEntity player = PlayerInGame();
            EntityEffectBroker broker = player != null ? GameManager.Instance.EntityEffectBroker : null;
            if (broker == null) return;
            var needed = new HashSet<int>();
            var carried = new HashSet<int>();
            foreach (DaggerfallUnityItem item in Carried(player))
            {
                PotionRecipe recipe = item.IsPotionRecipe ? broker.GetPotionRecipe(item.PotionRecipeKey) : null;
                if (recipe != null)
                    foreach (PotionRecipe.Ingredient ingredient in recipe.Ingredients) needed.Add(ingredient.id);
                else if (item.IsIngredient && !item.IsEnchanted)
                    carried.Add(item.TemplateIndex);
            }
            var wanted = new List<KeyValuePair<ItemGroups, int>>();
            var others = new List<KeyValuePair<ItemGroups, int>>();
            foreach (ItemGroups group in IngredientGroups)
                foreach (object value in DaggerfallWorkshop.DaggerfallUnity.Instance.ItemHelper.GetEnumArray(group))
                {
                    int index = Convert.ToInt32(value);
                    if (!carried.Add(index)) continue;
                    (needed.Contains(index) ? wanted : others).Add(new KeyValuePair<ItemGroups, int>(group, index));
                }
            int forRecipes = wanted.Count;
            for (int i = 0; i < OtherIngredients && others.Count > 0; i++)
            {
                int pick = UnityEngine.Random.Range(0, others.Count);
                wanted.Add(others[pick]);
                others.RemoveAt(pick);
            }
            int given = 0;
            foreach (KeyValuePair<ItemGroups, int> kind in wanted)
            {
                DaggerfallUnityItem item = ItemBuilder.CreateItem(kind.Key, kind.Value);
                if (item == null) continue;
                item.stackCount = OfEachIngredient;
                GivePotionItem(player, item);
                given++;
            }
            VRToast.Show(given == 0 ? "You have every ingredient" : given + " kinds of ingredients" + (forRecipes > 0 ? ", " + forRecipes + " for your recipes" : ""), 2f);
            Plugin.LoggerInstance.LogInfo("Debug: gave " + given + " kinds of ingredients, " + forRecipes + " for recipes");
            RefreshWindow();
        }

        // (never added to a stack the player has, so it can be told apart and taken away again)
        static void GivePotionItem(PlayerEntity player, DaggerfallUnityItem item)
        {
            player.Items.AddItem(item, ItemCollection.AddPosition.Back, true);
            givenPotionItems.Add(item);
        }

        public static void RemovePotionItems() { Remove(givenPotionItems); }

        public static void OpenPotionMaker()
        {
            if (PlayerInGame() == null) return;
            DaggerfallUI.PostMessage(DaggerfallUIMessages.dfuiOpenPotionMakerWindow);
        }

        // The window beside the settings shows what the player carries now
        static void RefreshWindow()
        {
            object top = DaggerfallUI.UIManager.TopWindow;
            // (the potion maker's list of recipes is over it)
            if (top is DaggerfallListPickerWindow) top = ((DaggerfallListPickerWindow)top).PreviousWindow;
            if (top is DaggerfallPotionMakerWindow && ((DaggerfallPotionMakerWindow)top).IsSetup)
                AccessTools.Method(typeof(DaggerfallPotionMakerWindow), "Refresh").Invoke(top, null);
            else if (top is DaggerfallInventoryWindow && ((DaggerfallInventoryWindow)top).IsSetup)
                ((DaggerfallInventoryWindow)top).Refresh();
        }

        const int GoldGiven = 5000;
        public static void GiveGold()
        {
            PlayerEntity player = PlayerInGame();
            if (player == null) return;
            player.GoldPieces += GoldGiven;
            VRToast.Show(GoldGiven + " gold", 1.5f);
        }

        // The player, or null on the title menu
        static PlayerEntity PlayerInGame()
        {
            if (VRUIInput.TrackedUI == null || DaggerfallUI.UIManager.TopWindow is DaggerfallStartWindow || GameManager.Instance == null) return null;
            return GameManager.Instance.PlayerEntity;
        }

        static void NeedSpellbook(PlayerEntity player)
        {
            if (!player.Items.Contains(ItemGroups.MiscItems, (int)MiscItems.Spellbook))
                DaggerfallWorkshop.DaggerfallUnity.Instance.ItemHelper.AddSpellbookItem(player);
        }

        [HarmonyPatch(typeof(FormulaHelper), nameof(FormulaHelper.CalculateTotalEffectCosts))]
        static class SpellCostPatch
        {
            static void Postfix(ref FormulaHelper.SpellCost __result)
            {
                if (CheapSpells) __result.spellPointCost = 1;
            }
        }

        public static void RemoveSpells()
        {
            PlayerEntity player = PlayerInGame();
            if (player == null) return;
            EffectBundleSettings[] spells = player.GetSpells();
            int removed = 0;
            for (int i = spells.Length - 1; i >= 0; i--)
                if (givenSpells.Contains(spells[i].Name))
                {
                    player.DeleteSpell(i);
                    removed++;
                }
            givenSpells.Clear();
            Removed(removed, "spell");
        }

        public static void RemoveGear() { Remove(given); }

        static void Remove(List<DaggerfallUnityItem> items)
        {
            PlayerEntity player = PlayerInGame();
            if (player == null) return;
            int removed = 0;
            foreach (DaggerfallUnityItem item in items)
            {
                player.ItemEquipTable.UnequipItem(item);
                if (!player.Items.Contains(item)) continue;
                player.Items.RemoveItem(item);
                removed++;
            }
            items.Clear();
            Removed(removed, "item");
            RefreshWindow();
        }

        static void Removed(int count, string what)
        {
            VRToast.Show(count == 0 ? "Nothing to remove" : "Removed " + count + " " + what + (count == 1 ? "" : "s"), 1.5f);
            Plugin.LoggerInstance.LogInfo("Debug: removed " + count + " given " + what + "s");
        }
    }
}
