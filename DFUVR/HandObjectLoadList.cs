using BepInEx;
using DaggerfallWorkshop;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DFUVR
{
    public class HandObjectLoadList : MonoBehaviour
    {
        // used when loading from asset bundles
        public string assetBundlePath { get; private set; }

        public WeaponTypes[] weaponTypes { get; private set; }
        public string assetName { get; private set; }
        public Vector3 unsheatedPositionOffset { get; private set; }
        public Quaternion unsheatedRotationOffset { get; private set; }
        public Vector3 sheatedPositionOffset { get; private set; }
        public Quaternion sheatedRotationOffset { get; private set; }
        public bool renderSheated { get; private set; }
        public bool resetPosition { get; private set; }
        public bool isActive { get; private set; }
        public Type collisionType { get; private set; }
        public Type colliderType { get; private set; }
        public Action<GameObject> postAction { get; private set; }
        private HandObjectLoadList(string assetBundlePath, Action<GameObject> postAction, Type collisionType, Type colliderType, WeaponTypes[] weaponTypes, string assetName, Vector3 unsheatedPositionOffset, Quaternion unsheatedRotationOffset, Vector3 sheatedPositionOffset, Quaternion sheatedRotationOffset, bool renderSheated = false, bool resetPosition = false, bool isActive = false)
        {
            this.assetBundlePath = assetBundlePath;

            this.collisionType = collisionType;
            this.colliderType = colliderType;
            this.weaponTypes = weaponTypes;
            this.assetName = assetName;
            this.unsheatedPositionOffset = unsheatedPositionOffset;
            this.unsheatedRotationOffset = unsheatedRotationOffset;
            this.sheatedPositionOffset = sheatedPositionOffset;
            this.sheatedRotationOffset = sheatedRotationOffset;
            this.renderSheated = renderSheated;
            this.resetPosition = resetPosition;
            this.isActive = isActive;
            this.postAction = postAction;
        }

        public static readonly List<HandObjectLoadList> handObjectLoadList = new List<HandObjectLoadList>()
        {
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(MeshCollider), new[] { WeaponTypes.LongBlade, WeaponTypes.LongBlade_Magic }, "Sword", Vector3.zero, Quaternion.identity, Vector3.zero, Quaternion.identity, true, true, true),
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(MeshCollider), new[] { WeaponTypes.Dagger, WeaponTypes.Dagger_Magic }, "Steel_Dagger_512", Vector3.zero, Quaternion.Euler(0, 90, 90), Vector3.zero, Quaternion.Euler(0, 90, 90), true),
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(MeshCollider), new[] { WeaponTypes.Battleaxe, WeaponTypes.Battleaxe_Magic }, "MM_Axe_01_01_lod2", Vector3.zero, Quaternion.Euler(0, -90, 90), Vector3.zero, Quaternion.Euler(0, 180, 180)),
            new HandObjectLoadList("AssetBundles/weapons", null, null, null, new[] { WeaponTypes.None }, "Sheath", Vector3.zero, Quaternion.identity, Vector3.zero, Quaternion.identity, true),
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(MeshCollider), new[] { WeaponTypes.Mace, WeaponTypes.Mace_Magic }, "mace", new Vector3(0, 0, 0.1f), Quaternion.Euler(90, 0, 0), new Vector3(0, 0, 0.1f), Quaternion.Euler(90, 0, 0)),
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(MeshCollider), new[] { WeaponTypes.Flail, WeaponTypes.Flail_Magic }, "mace", new Vector3(0, 0, 0.1f), Quaternion.Euler(90, 0, 0), new Vector3(0, 0, 0.1f), Quaternion.Euler(90, 0, 0)),
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(BoxCollider), new[] { WeaponTypes.Warhammer, WeaponTypes.Warhammer_Magic }, "Warhammer_1", Vector3.zero, Quaternion.Euler(0, 0, 90), Vector3.zero, Quaternion.identity),
            new HandObjectLoadList("AssetBundles/weapons", null, typeof(WeaponCollision), typeof(BoxCollider), new[] { WeaponTypes.Staff, WeaponTypes.Staff_Magic }, "Staff_1", Vector3.zero, Quaternion.identity, Vector3.zero, Quaternion.identity),
            new HandObjectLoadList("AssetBundles/weapons", BowPostAction, null, typeof(SphereCollider), new[] { WeaponTypes.Bow }, "Crossbow", Vector3.zero, Quaternion.Euler(270, 90, 0), Vector3.zero, Quaternion.Euler(270, 90, 0)),
            new HandObjectLoadList("AssetBundles/hands", HandPostAction, typeof(WeaponCollision), typeof(SphereCollider), new[] { WeaponTypes.Melee, WeaponTypes.Werecreature }, "rHandClosed", new Vector3(0, 0, -0.05f), Quaternion.Euler(20, 10, 270), Vector3.zero, Quaternion.identity)
        };

        /// <summary>
        /// Load all objects that can be held in hand.
        /// The objects are loaded from the list above.
        /// </summary>
        public static void LoadAllHandObjects(Dictionary<WeaponTypes, HandObject> handObjectDictionary, Dictionary<string, HandObject> handObjectDictionaryByName)
        {
            AssetBundle currentBundle = null;
            string currentBundlePath = string.Empty;

            foreach (var handObjectLoad in handObjectLoadList)
            {
                Plugin.LoggerInstance.LogInfo("Loading HandObject: " + handObjectLoad.assetName);

                GameObject gameObject = null;
                // Models come from the plugin's own asset bundles
                if (handObjectLoad.assetBundlePath != currentBundlePath)
                {
                    currentBundlePath = handObjectLoad.assetBundlePath;
                    currentBundle?.Unload(false);

                    string assetBundlePath = Path.Combine(Paths.PluginPath, currentBundlePath);
                    currentBundle = AssetBundle.LoadFromFile(assetBundlePath);
                    if (currentBundle == null)
                    {
                        Plugin.LoggerInstance.LogError($"Failed to load AssetBundle from path '{handObjectLoad.assetBundlePath}'.");
                        continue;
                    }
                }

                gameObject = Instantiate(currentBundle.LoadAsset<GameObject>(handObjectLoad.assetName));
                if (gameObject == null)
                    Plugin.LoggerInstance.LogError($"Failed to load asset '{handObjectLoad.assetName}' from AssetBundle.");

                // if it has collisionType, it means it has both Collision and Collider
                if (handObjectLoad.collisionType != null)
                {
                    var collider = gameObject.GetComponent(handObjectLoad.colliderType) as Collider;
                    if (collider == null)
                    {
                        if (handObjectLoad.colliderType == typeof(MeshCollider))
                        {
                            var meshFilter = gameObject.GetComponentInChildren<MeshFilter>();
                            if (meshFilter == null)
                            {
                                Plugin.LoggerInstance.LogError($"Failed to find mesh from '{handObjectLoad.assetName}'. Components:");
                                foreach (var component in gameObject.GetComponentsInChildren<Component>())
                                    Plugin.LoggerInstance.LogError($"{component.GetType().Name}");
                            }
                            else
                            {
                                if (!meshFilter.sharedMesh.isReadable)
                                {
                                    Plugin.LoggerInstance.LogWarning($"Mesh for '{handObjectLoad.assetName}' is not readable, collision may not work properly. Adding BoxCollider as replacement.");

                                    BoxCollider boxCollider = gameObject.AddComponent<BoxCollider>();
                                    boxCollider.size = meshFilter.mesh.bounds.size;
                                    boxCollider.center = meshFilter.mesh.bounds.center;
                                    collider = boxCollider;
                                }
                                else
                                {
                                    var newCollider = gameObject.AddComponent(handObjectLoad.colliderType) as MeshCollider;
                                    newCollider.convex = true;
                                    newCollider.sharedMesh = meshFilter.sharedMesh;
                                    collider = newCollider;
                                }
                            }
                        }
                        else
                            collider = gameObject.AddComponent(handObjectLoad.colliderType) as Collider;
                    }

                    if (collider == null)
                        Plugin.LoggerInstance.LogError($"Failed to add collider of type '{handObjectLoad.colliderType}' to '{handObjectLoad.assetName}'.");
                    else
                        collider.isTrigger = true;

                    gameObject.AddComponent(handObjectLoad.collisionType);
                }
                // only collider
                else if (handObjectLoad.colliderType != null)
                {
                    var collider = gameObject.AddComponent(handObjectLoad.colliderType) as Collider;
                    if (collider == null)
                        Plugin.LoggerInstance.LogError($"Failed to add collider of type '{handObjectLoad.colliderType}' to '{handObjectLoad.assetName}'.");
                    else
                        collider.isTrigger = true;
                }

                gameObject.SetActive(handObjectLoad.isActive);

                if (handObjectLoad.resetPosition)
                {
                    gameObject.transform.position = Vector3.zero;
                    gameObject.transform.rotation = Quaternion.identity;
                }

                // these are for defaults per weapon type
                if (handObjectLoad.weaponTypes != null)
                {
                    foreach (var type in handObjectLoad.weaponTypes)
                    {
                        if (!handObjectDictionary.ContainsKey(type))
                            handObjectDictionary.Add(type, new HandObject(handObjectLoad, gameObject));
                    }
                }
                // this is for accessing by name later
                else if (!string.IsNullOrEmpty(handObjectLoad.assetName))
                {
                    handObjectDictionaryByName.Add(handObjectLoad.assetName, new HandObject(handObjectLoad, gameObject));
                }

                handObjectLoad.postAction?.Invoke(gameObject);

                Plugin.LoggerInstance.LogInfo($"Loaded ${handObjectLoad.assetName}.");
            }

            //handObjectDictionary[WeaponTypes.LongBlade].gameObject.AddComponent<DebugColliders>();

            currentBundle?.Unload(false);
        }

        private static void BowPostAction(GameObject bow)
        {
            bow.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        }

        private static void HandPostAction(GameObject meleeHandR)
        {
            try
            {
                var sword = Var.handObjects[WeaponTypes.LongBlade].gameObject;
                meleeHandR.transform.GetChild(2).GetComponent<SkinnedMeshRenderer>().material = sword.GetComponent<MeshRenderer>().material;
                sword.SetActive(false);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError(e);
            }
        }

        public override string ToString()
        {
            return $"HandObjectLoadList(weaponTypes={string.Join(",", weaponTypes)}, assetName={assetName}, sheatedPositionOffset={unsheatedPositionOffset}, sheatedRotationOffset={unsheatedRotationOffset}, unsheatedPositionOffset={sheatedPositionOffset}, unsheatedRotationOffset={sheatedRotationOffset}, renderUnsheated={renderSheated}, resetPosition={resetPosition}, isActive={isActive}, collisionType={collisionType}, colliderType={colliderType}, postAction={(postAction != null ? postAction.Method.Name : "null")})";
        }
    }
}
