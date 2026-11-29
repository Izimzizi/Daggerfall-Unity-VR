using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.XR;
using Valve.VR;

namespace DFUVR
{
    // Shows the controller model SteamVR provides for the connected device (Frame, Touch, Index, wands...)
    // instead of the bundled Vive wand. The bundled model stays as a child and is only shown when
    // the runtime isn't OpenVR or the SteamVR model can't be loaded.
    //
    // Lives on Hands.rHand / Hands.lHand, which are children of the tracked hand objects at identity.
    // SteamVR render models are authored in the controller's raw pose space, which is what Unity's
    // TrackedPoseDriver reports, so the model needs no offset.
    public class ControllerRenderModel : MonoBehaviour
    {
        public VRHand hand;
        public GameObject fallback;
        // Material whose shader is known to be in the build (taken from the bundled controller)
        public Material template;

        const float CheckInterval = 1f;

        string loadedName;
        string loadingName;
        GameObject modelRoot;
        GameObject pendingRoot;
        float nextCheck;

        static readonly Dictionary<int, Texture2D> textureCache = new Dictionary<int, Texture2D>();

        void Update()
        {
            if (loadingName != null || Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + CheckInterval;

            if (XRSettings.loadedDeviceName != "OpenVR")
                return;

            string name = CurrentModelName();
            // Keep whatever is showing while the controller is off or between devices
            if (string.IsNullOrEmpty(name) || name == loadedName)
                return;
            StartCoroutine(Load(name));
        }

        string CurrentModelName()
        {
            try
            {
                CVRSystem system = OpenVR.System;
                if (system == null) return null;
                uint device = system.GetTrackedDeviceIndexForControllerRole(
                    hand == VRHand.Left ? ETrackedControllerRole.LeftHand : ETrackedControllerRole.RightHand);
                if (device == OpenVR.k_unTrackedDeviceIndexInvalid) return null;
                string name = SteamVRInputBackend.DeviceString(system, device, ETrackedDeviceProperty.Prop_RenderModelName_String);
                return name == "?" ? null : name;
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Controller model lookup failed: " + e.Message);
                nextCheck = float.MaxValue;
                return null;
            }
        }

        // A model either is a single mesh, or (most current controllers) a set of components
        // (body, buttons, sticks...), each with its own mesh and rest transform.
        IEnumerator Load(string name)
        {
            loadingName = name;
            CVRRenderModels models = OpenVR.RenderModels;
            if (models == null) { loadingName = null; yield break; }

            GameObject root = new GameObject("SteamVRModel_" + name);
            root.layer = gameObject.layer;
            root.SetActive(false);
            root.transform.SetParent(transform, false);
            pendingRoot = root;

            int built = 0;
            uint componentCount = models.GetComponentCount(name);
            if (componentCount == 0)
            {
                IEnumerator part = BuildPart(models, name, root.transform, Vector3.zero, Quaternion.identity);
                while (part.MoveNext()) yield return part.Current;
                if (root.transform.childCount > 0) built++;
            }
            else
            {
                StringBuilder buffer = new StringBuilder(256);
                for (uint i = 0; i < componentCount; i++)
                {
                    buffer.Length = 0;
                    if (models.GetComponentName(name, i, buffer, (uint)buffer.Capacity) == 0) continue;
                    string component = buffer.ToString();

                    buffer.Length = 0;
                    // Components without a mesh are attach points (tip, base, handgrip)
                    if (models.GetComponentRenderModelName(name, component, buffer, (uint)buffer.Capacity) == 0) continue;
                    string componentModel = buffer.ToString();

                    VRControllerState_t controllerState = new VRControllerState_t();
                    RenderModel_ControllerMode_State_t modeState = new RenderModel_ControllerMode_State_t();
                    RenderModel_ComponentState_t componentState = new RenderModel_ComponentState_t();
                    Vector3 position = Vector3.zero;
                    Quaternion rotation = Quaternion.identity;
                    if (models.GetComponentState(name, component, ref controllerState, ref modeState, ref componentState))
                    {
                        if ((componentState.uProperties & (uint)EVRComponentProperty.IsVisible) == 0) continue;
                        // RenderModel places the component's mesh; Local is its attach point (e.g. the tip), not the mesh
                        SteamVRInputBackend.ToUnity(componentState.mTrackingToComponentRenderModel, out position, out rotation);
                    }

                    int before = root.transform.childCount;
                    IEnumerator part = BuildPart(models, componentModel, root.transform, position, rotation);
                    while (part.MoveNext()) yield return part.Current;
                    if (root.transform.childCount > before) built++;
                }
            }

            if (built > 0)
            {
                if (modelRoot != null) Destroy(modelRoot);
                modelRoot = root;
                modelRoot.SetActive(true);
                if (fallback != null) fallback.SetActive(false);
                loadedName = name;
                Plugin.LoggerInstance.LogInfo((hand == VRHand.Left ? "Left" : "Right") + " controller model: SteamVR '" + name + "' (" + built + " parts)");
            }
            else
            {
                Destroy(root);
                // Don't retry a model that can't be built; keep the bundled one
                loadedName = name;
                Plugin.LoggerInstance.LogWarning("Could not load SteamVR controller model '" + name + "'; using the bundled model");
            }
            pendingRoot = null;
            loadingName = null;
        }

        IEnumerator BuildPart(CVRRenderModels models, string modelName, Transform parent, Vector3 position, Quaternion rotation)
        {
            IntPtr modelPtr = IntPtr.Zero;
            EVRRenderModelError error;
            while ((error = models.LoadRenderModel_Async(modelName, ref modelPtr)) == EVRRenderModelError.Loading)
                yield return null;
            if (error != EVRRenderModelError.None || modelPtr == IntPtr.Zero)
            {
                Plugin.LoggerInstance.LogWarning("Render model '" + modelName + "': " + error);
                yield break;
            }

            RenderModel_t model = (RenderModel_t)Marshal.PtrToStructure(modelPtr, typeof(RenderModel_t));
            Mesh mesh = BuildMesh(model);
            int textureId = model.diffuseTextureId;
            models.FreeRenderModel(modelPtr);

            Texture2D texture = null;
            if (textureId >= 0 && !textureCache.TryGetValue(textureId, out texture))
            {
                IntPtr texturePtr = IntPtr.Zero;
                while ((error = models.LoadTexture_Async(textureId, ref texturePtr)) == EVRRenderModelError.Loading)
                    yield return null;
                if (error == EVRRenderModelError.None && texturePtr != IntPtr.Zero)
                {
                    texture = BuildTexture((RenderModel_TextureMap_t)Marshal.PtrToStructure(texturePtr, typeof(RenderModel_TextureMap_t)));
                    models.FreeTexture(texturePtr);
                }
                textureCache[textureId] = texture;
            }

            GameObject part = new GameObject(modelName);
            part.layer = parent.gameObject.layer;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            Material material = template != null ? new Material(template.shader) : new Material(Shader.Find("Standard"));
            material.color = Color.white;
            if (texture != null) material.mainTexture = texture;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        static Mesh BuildMesh(RenderModel_t model)
        {
            int vertexSize = Marshal.SizeOf(typeof(RenderModel_Vertex_t));
            Vector3[] vertices = new Vector3[model.unVertexCount];
            Vector3[] normals = new Vector3[model.unVertexCount];
            Vector2[] uv = new Vector2[model.unVertexCount];
            for (int i = 0; i < model.unVertexCount; i++)
            {
                RenderModel_Vertex_t vertex = (RenderModel_Vertex_t)Marshal.PtrToStructure(
                    new IntPtr(model.rVertexData.ToInt64() + i * vertexSize), typeof(RenderModel_Vertex_t));
                // Right-handed to left-handed: flip Z
                vertices[i] = new Vector3(vertex.vPosition.v0, vertex.vPosition.v1, -vertex.vPosition.v2);
                normals[i] = new Vector3(vertex.vNormal.v0, vertex.vNormal.v1, -vertex.vNormal.v2);
                uv[i] = new Vector2(vertex.rfTextureCoord0, vertex.rfTextureCoord1);
            }

            int indexCount = (int)model.unTriangleCount * 3;
            short[] indices = new short[indexCount];
            Marshal.Copy(model.rIndexData, indices, 0, indexCount);
            int[] triangles = new int[indexCount];
            // Flipping Z mirrors the mesh, so reverse the winding to keep faces pointing out
            for (int t = 0; t < model.unTriangleCount; t++)
            {
                triangles[t * 3 + 0] = (ushort)indices[t * 3 + 2];
                triangles[t * 3 + 1] = (ushort)indices[t * 3 + 1];
                triangles[t * 3 + 2] = (ushort)indices[t * 3 + 0];
            }

            Mesh mesh = new Mesh();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        static Texture2D BuildTexture(RenderModel_TextureMap_t map)
        {
            if (map.format != EVRRenderModelTextureFormat.RGBA8_SRGB)
            {
                Plugin.LoggerInstance.LogWarning("Unsupported controller texture format " + map.format);
                return null;
            }
            int width = map.unWidth, height = map.unHeight;
            byte[] data = new byte[width * height * 4];
            Marshal.Copy(map.rubTextureMapData, data, 0, data.Length);
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.LoadRawTextureData(data);
            texture.Apply();
            return texture;
        }

        // Hiding the hands deactivates this object, which stops a load midway; start over next time
        void OnDisable()
        {
            StopAllCoroutines();
            if (pendingRoot != null) Destroy(pendingRoot);
            pendingRoot = null;
            loadingName = null;
            nextCheck = 0;
        }
    }
}
