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
    // Debug page of the VR settings window: gives the player any weapon in any material and equips it, so held
    // weapon models can be checked quickly. Weapons given here are tracked and can all be removed again.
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

        public static void NextMaterial()
        {
            materialIndex = (materialIndex + 1) % materials.Length;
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
        public static string CheapSpellsLabel { get { return CheapSpells ? "Spells Cost 1: On" : "Spells Cost 1: Off"; } }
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

        public static void RemoveGiven()
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (player == null)
                return;
            EffectBundleSettings[] spells = player.GetSpells();
            for (int i = spells.Length - 1; i >= 0; i--)
                if (givenSpells.Contains(spells[i].Name))
                    player.DeleteSpell(i);
            givenSpells.Clear();
            foreach (DaggerfallUnityItem item in given)
            {
                player.ItemEquipTable.UnequipItem(item);
                if (player.Items.Contains(item))
                    player.Items.RemoveItem(item);
            }
            Plugin.LoggerInstance.LogInfo("Debug: removed " + given.Count + " given items");
            given.Clear();
        }
    }
}
