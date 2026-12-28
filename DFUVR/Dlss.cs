using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

namespace DFUVR
{
    // NVIDIA DLAA (DLSS at native resolution) as the VR camera's post-process anti-aliasing ("post=dlaa",
    // VRPostProcess). The VR camera's PostProcessLayer stays in its TAA mode, so PPv2 still jitters the eyes'
    // projections, asks for depth and motion vectors, and runs the anti-aliasing first, on HDR colour before
    // tonemapping; a prefix on TemporalAntialiasing.Render (DlssTaaPatch) replaces TAA's resolve with DLSS.
    // Multi-pass stereo post-processes each eye on its own, so there are two DLSS features, one per eye
    // (context.xrActiveEye), each with its own history.
    //
    // The work is in a native plugin, BepInEx/plugins/DFUVR_DLSS/DFUVR_DLSS.dll (native/DFUVR_DLSS, built by
    // tools/build_dlss.ps1 against NVIDIA's DLSS SDK), beside NVIDIA's nvngx_dlss.dll. It runs on the render
    // thread from CommandBuffer.IssuePluginEventAndData and finds the D3D11 device from a texture of ours.
    // PPv2's source and the camera's depth and motion vectors have no native pointers, so they are copied into
    // RenderTextures of ours, and DLSS's output is copied to PPv2's destination.
    //
    // No DLL, not D3D11, not an NVIDIA RTX GPU, an old driver or a failed DLSS feature: VRPostProcess falls
    // back to SMAA and the Graphics section shows why (Name). The native plugin's messages go to the log.
    public static class Dlss
    {
        const string Dll = "DFUVR_DLSS";

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryW(string path);

        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        // The plugin's exports, looked up in the module LoadLibraryW loaded: Mono's [DllImport] searches its own
        // folders by full path and doesn't find a DLL in BepInEx/plugins/DFUVR_DLSS, loaded or not
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetRenderEventFuncFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)] delegate void SetPathsFn(string data, string dll);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int IntFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void VoidFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadLogFn(byte[] buffer, int size);

        static GetRenderEventFuncFn DLSS_GetRenderEventFunc;
        static SetPathsFn DLSS_SetPaths;
        static IntFn DLSS_State;
        static VoidFn DLSS_ClearFailure;
        static ReadLogFn DLSS_ReadLog;

        static T Export<T>(IntPtr module, string name) where T : class
        {
            IntPtr fn = GetProcAddress(module, name);
            if (fn == IntPtr.Zero) throw new EntryPointNotFoundException(name + " not found in " + Dll + ".dll");
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }

        const int EventInit = 1, EventEvaluate = 2, EventReleaseAll = 3;

        // NVSDK_NGX_DLSS_Feature_Flags
        const int FlagIsHDR = 1 << 0, FlagDepthInverted = 1 << 3, FlagAutoExposure = 1 << 6;

        // Laid out like EvalData in DFUVR_DLSS.cpp
        [StructLayout(LayoutKind.Sequential)]
        struct EvalData
        {
            public IntPtr color, depth, motion, output;
            public int eye, width, height, reset;
            public float jitterX, jitterY, mvScaleX, mvScaleY;
            public int preset, flags;
            public float frameMs;
        }

        public enum Status { Off, Loading, Ready, Unavailable, Failed }

        public static Status State = Status.Off;
        static string reason = "";
        static IntPtr renderEvent;
        static RenderTexture initTexture;
        static float nextPoll;

        // The Graphics section's value while DLAA is chosen
        public static string Name
        {
            get
            {
                switch (State)
                {
                    case Status.Ready: return "DLAA";
                    case Status.Loading: return "DLAA (...)";
                    case Status.Failed: return "DLAA (failed)";
                    default: return "DLAA (n/a)";
                }
            }
        }

        public static string Reason { get { return reason; } }

        // DLSS is running on the VR camera (VRPostProcess keeps the layer in TAA mode for it)
        public static bool Ready { get { return State == Status.Ready; } }

        // Called while DLAA is chosen (VRPostProcess.Sync): loads the plugin once, then follows its state
        public static void Request()
        {
            if (State == Status.Off) Load();
            Poll();
        }

        // Choosing DLAA again after a failure tries again
        public static void Retry()
        {
            if (State != Status.Failed) return;
            managedFailure = false;
            try { if (DLSS_ClearFailure != null) { DLSS_ClearFailure(); State = Status.Loading; } }
            catch (Exception) { }
        }

        static void Load()
        {
            State = Status.Unavailable;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
            {
                Fail("DLAA needs Direct3D 11 (the game runs " + SystemInfo.graphicsDeviceType + ")");
                return;
            }
            string folder = Path.Combine(Paths.PluginPath, Dll);
            string path = Path.Combine(folder, Dll + ".dll");
            if (!File.Exists(path))
            {
                Fail("DLAA: " + path + " isn't installed");
                return;
            }
            IntPtr module = LoadLibraryW(path);
            if (module == IntPtr.Zero)
            {
                Fail("DLAA: couldn't load " + path + " (error " + Marshal.GetLastWin32Error() + ")");
                return;
            }
            try
            {
                DLSS_GetRenderEventFunc = Export<GetRenderEventFuncFn>(module, "DLSS_GetRenderEventFunc");
                DLSS_SetPaths = Export<SetPathsFn>(module, "DLSS_SetPaths");
                DLSS_State = Export<IntFn>(module, "DLSS_State");
                DLSS_ClearFailure = Export<VoidFn>(module, "DLSS_ClearFailure");
                DLSS_ReadLog = Export<ReadLogFn>(module, "DLSS_ReadLog");

                string data = Path.Combine(Application.persistentDataPath, Dll);
                Directory.CreateDirectory(data);
                DLSS_SetPaths(data, folder);
                renderEvent = DLSS_GetRenderEventFunc();

                // NGX starts on the render thread, with the device found from this texture
                initTexture = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32);
                initTexture.name = "DFUVR DLSS init";
                initTexture.Create();
                var cmd = new CommandBuffer { name = "DFUVR DLSS init" };
                cmd.IssuePluginEventAndData(renderEvent, EventInit, initTexture.GetNativeTexturePtr());
                Graphics.ExecuteCommandBuffer(cmd);
                cmd.Release();
                State = Status.Loading;
                Plugin.LoggerInstance.LogInfo("DLAA: starting NVIDIA DLSS (" + SystemInfo.graphicsDeviceName + ")");
            }
            catch (Exception e)
            {
                Fail("DLAA: " + e.GetType().Name + ": " + e.Message);
            }
        }

        static bool managedFailure;

        // A failure on the C# side (the native plugin still reports ready)
        public static void MarkFailed(string why)
        {
            managedFailure = true;
            State = Status.Failed;
            Fail(why);
        }

        static void Fail(string why)
        {
            reason = why;
            Plugin.LoggerInstance.LogWarning(why + "; post-process AA falls back to SMAA");
        }

        static readonly byte[] logBuffer = new byte[8192];

        static void Poll()
        {
            if (State == Status.Off || State == Status.Unavailable && renderEvent == IntPtr.Zero) return;
            if (Time.unscaledTime < nextPoll && State == Status.Ready) return;
            nextPoll = Time.unscaledTime + 0.5f;
            try
            {
                int count;
                while ((count = DLSS_ReadLog(logBuffer, logBuffer.Length)) > 0)
                    foreach (string line in System.Text.Encoding.UTF8.GetString(logBuffer, 0, count).Split('\n'))
                        if (line.Trim().Length > 0) Plugin.LoggerInstance.LogInfo("DLSS: " + line.TrimEnd());

                Status was = State;
                switch (DLSS_State())
                {
                    case 1: State = Status.Ready; break;
                    case -1: State = Status.Unavailable; break;
                    case -2: State = Status.Failed; break;
                    default: State = Status.Loading; break;
                }
                if (managedFailure) State = Status.Failed;
                if (State != was)
                {
                    if (State == Status.Ready) { reason = ""; resetAll = true; }
                    else if (State == Status.Unavailable) Fail("DLAA isn't available on this GPU or driver");
                    else if (State == Status.Failed) Fail("DLAA failed (see the DLSS lines above)");
                    if (initTexture != null && State != Status.Loading) { initTexture.Release(); UnityEngine.Object.Destroy(initTexture); initTexture = null; }
                }
            }
            catch (Exception e)
            {
                State = Status.Unavailable;
                Fail("DLAA: " + e.Message);
            }
        }

        // Frees the DLSS features (their VRAM) when DLAA isn't chosen any more
        public static void ReleaseFeatures()
        {
            if (renderEvent == IntPtr.Zero) return;
            var cmd = new CommandBuffer { name = "DFUVR DLSS release" };
            cmd.IssuePluginEventAndData(renderEvent, EventReleaseAll, IntPtr.Zero);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            for (int i = 0; i < eyes.Length; i++) eyes[i].Release();
        }

        static bool resetAll;

        // Throws away DLSS's history (a cut, a load)
        public static void ResetHistory() { resetAll = true; }

        // TEMPORARY tuning switches (the settings window's Debug page, not saved)
        public static int JitterSigns = 0;
        static readonly string[] JitterNames = { "-x -y", "-x +y", "+x -y", "+x +y" };
        public static string JitterName { get { return JitterNames[JitterSigns]; } }
        public static void StepJitter(int step) { JitterSigns = VRSettingsWindow.Cycle(JitterSigns, step, JitterNames.Length); ResetHistory(); }

        public static bool MotionFlipY;
        public static string MotionName { get { return MotionFlipY ? "-x +y" : "-x -y"; } }
        public static void ToggleMotion() { MotionFlipY = !MotionFlipY; ResetHistory(); }

        // NVSDK_NGX_DLSS_Hint_Render_Preset, the Graphics section's DLSS Preset (saved in Settings.txt line 16 as
        // "dlss="): NVIDIA's default (K for DLAA), the transformer presets K and J, the performance modes' L and M
        // (slow at native resolution: 42-46 fps on an RTX 5070 Ti), and F, the last CNN one (cheap). The leaves that
        // once swam with K and J were the trees missing from the depth texture (see Billboard.cginc), not the preset.
        static readonly int[] Presets = { 0, 11, 10, 12, 13, 6 };
        static readonly string[] PresetNames = { "Default", "K", "J", "L", "M", "F" };
        static readonly string[] PresetTokens = { "default", "k", "j", "l", "m", "f" };
        static int preset;
        public static string PresetName { get { return PresetNames[preset]; } }
        public static string PresetToken
        {
            get { return PresetTokens[preset]; }
            set { int i = Array.IndexOf(PresetTokens, value); if (i >= 0) preset = i; }
        }
        public static void StepPreset(int step)
        {
            preset = (preset + step + Presets.Length) % Presets.Length;
            Var.SaveOptions();
        }

        // Per eye: our copies of PPv2's input, DLSS's output, and a ring of evaluation parameters (the render
        // thread reads them after the main thread has moved on, so each frame's call gets its own block)
        class EyeTargets
        {
            public RenderTexture color, depth, motion, output;
            public IntPtr pColor, pDepth, pMotion, pOutput;
            public int width, height, lastFrame = -10, slot;
            public IntPtr ring;
            public const int Slots = 8;

            public bool Ensure(int w, int h)
            {
                if (ring == IntPtr.Zero) ring = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(EvalData)) * Slots);
                if (color != null && width == w && height == h && color.IsCreated() && output.IsCreated()) return false;
                Release();
                width = w; height = h;
                color = Make(w, h, RenderTextureFormat.ARGBHalf, false, "color");
                depth = Make(w, h, RenderTextureFormat.RFloat, false, "depth");
                motion = Make(w, h, RenderTextureFormat.RGHalf, false, "motion");
                output = Make(w, h, RenderTextureFormat.ARGBHalf, true, "output");
                pColor = color.GetNativeTexturePtr();
                pDepth = depth.GetNativeTexturePtr();
                pMotion = motion.GetNativeTexturePtr();
                pOutput = output.GetNativeTexturePtr();
                return true;
            }

            static RenderTexture Make(int w, int h, RenderTextureFormat format, bool uav, string name)
            {
                var rt = new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear);
                rt.name = "DFUVR DLSS " + name;
                rt.enableRandomWrite = uav;
                rt.useMipMap = false;
                rt.antiAliasing = 1;
                rt.filterMode = FilterMode.Point;
                rt.Create();
                return rt;
            }

            public void Release()
            {
                foreach (RenderTexture rt in new[] { color, depth, motion, output })
                    if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
                color = depth = motion = output = null;
                width = height = 0;
            }

            public IntPtr Next()
            {
                slot = (slot + 1) % Slots;
                return new IntPtr(ring.ToInt64() + slot * Marshal.SizeOf(typeof(EvalData)));
            }
        }

        static readonly EyeTargets[] eyes = { new EyeTargets(), new EyeTargets() };

        static bool loggedFirst;

        // In place of TemporalAntialiasing.Render for the VR camera; false leaves it to TAA
        public static bool Render(TemporalAntialiasing taa, PostProcessRenderContext context)
        {
            if (!Ready || renderEvent == IntPtr.Zero) return false;
            int eyeIndex = context.stereoActive ? Mathf.Clamp(context.xrActiveEye, 0, 1) : 0;
            int w = context.width, h = context.height;
            if (w <= 0 || h <= 0) return false;
            EyeTargets eye = eyes[eyeIndex];
            bool reset = eye.Ensure(w, h) || resetAll || Time.frameCount - eye.lastFrame > 2;
            if (eyeIndex == 1 || !context.stereoActive) resetAll = false;
            eye.lastFrame = Time.frameCount;

            bool hdr = context.sourceFormat == RenderTextureFormat.ARGBHalf || context.sourceFormat == RenderTextureFormat.ARGBFloat ||
                context.sourceFormat == RenderTextureFormat.RGB111110Float || context.sourceFormat == RenderTextureFormat.DefaultHDR;
            int flags = FlagAutoExposure | (hdr ? FlagIsHDR : 0) | (SystemInfo.usesReversedZBuffer ? FlagDepthInverted : 0);

            // PPv2's jitter is in pixels, the offset it added to the projection; DLSS wants where the sample was
            Vector2 j = taa.jitter;
            var data = new EvalData
            {
                color = eye.pColor, depth = eye.pDepth, motion = eye.pMotion, output = eye.pOutput,
                eye = eyeIndex, width = w, height = h, reset = reset ? 1 : 0,
                jitterX = (JitterSigns & 2) != 0 ? j.x : -j.x,
                jitterY = (JitterSigns & 1) != 0 ? j.y : -j.y,
                // Unity's motion vectors are current minus previous in UV units; DLSS wants pixels to the previous
                mvScaleX = -w,
                mvScaleY = MotionFlipY ? h : -h,
                preset = Presets[preset],
                flags = flags,
                frameMs = Time.unscaledDeltaTime * 1000f,
            };
            IntPtr block = eye.Next();
            Marshal.StructureToPtr(data, block, false);

            CommandBuffer cmd = context.command;
            cmd.BeginSample("DLAA");
            cmd.BlitFullscreenTriangle(context.source, eye.color);
            cmd.BlitFullscreenTriangle(new RenderTargetIdentifier(BuiltinRenderTextureType.Depth), eye.depth);
            cmd.BlitFullscreenTriangle(new RenderTargetIdentifier(BuiltinRenderTextureType.MotionVectors), eye.motion);
            cmd.IssuePluginEventAndData(renderEvent, EventEvaluate, block);
            cmd.BlitFullscreenTriangle(eye.output, context.destination);
            cmd.EndSample("DLAA");

            if (!loggedFirst)
            {
                loggedFirst = true;
                Plugin.LoggerInstance.LogInfo("DLAA: eye " + eyeIndex + " " + w + "x" + h + ", source " + context.sourceFormat +
                    ", flags " + flags + ", jitter " + j.x.ToString("F3") + "," + j.y.ToString("F3"));
            }
            return true;
        }
    }

    // DLSS takes over TAA's resolve on the VR camera while DLAA is chosen and running
    [HarmonyPatch]
    static class DlssTaaPatch
    {
        static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(TemporalAntialiasing), "Render", new[] { typeof(PostProcessRenderContext) });
        }

        static bool Prefix(TemporalAntialiasing __instance, PostProcessRenderContext context)
        {
            if (!VRPostProcess.DlaaChosen || context == null || context.camera == null || context.camera != Var.VRCamera) return true;
            try
            {
                return !Dlss.Render(__instance, context);
            }
            catch (Exception e)
            {
                Dlss.MarkFailed("DLAA failed: " + e);
                return true;
            }
        }
    }
}
