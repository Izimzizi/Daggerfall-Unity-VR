using System;
using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;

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

        public static void RemoveGiven()
        {
            PlayerEntity player = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (player == null)
                return;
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
