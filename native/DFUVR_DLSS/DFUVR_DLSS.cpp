// DFUVR_DLSS: NVIDIA DLSS (DLAA) for DFUVR's VR camera, through NGX's D3D11 API.
//
// Everything that touches D3D11 runs on Unity's render thread, from CommandBuffer.IssuePluginEventAndData
// with the callback GetRenderEventAndDataFunc returns. The device comes from the native pointer of a texture
// the C# side made (ID3D11Resource::GetDevice), so this doesn't need Unity's plugin interface.
// The C# side (DFUVR/Dlss.cs) polls DLSS_State and DLSS_ReadLog on the main thread.
//
// Built by tools/build_dlss.ps1 against NVIDIA's DLSS SDK (fetched by tools/fetch_dlss_sdk.ps1, not in this
// repo). This file is DFUVR's own code under the repo's MIT licence; the built DLL also contains NVIDIA's
// nvsdk_ngx_s.lib and is distributed under NVIDIA's RTX SDKs licence terms.

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <mutex>
#include <string>
#include "nvsdk_ngx_helpers.h"
#include "nvsdk_ngx_helpers_d3d.h"

#define EXPORT extern "C" __declspec(dllexport)

namespace
{
    // DFUVR's NGX project ID (no NVIDIA application ID; NVSDK_NGX_ENGINE_TYPE_CUSTOM)
    const char* ProjectId = "564f64f5-586d-4800-8820-39de9937e58d";

    enum State { StateNone = 0, StateReady = 1, StateUnavailable = -1, StateFailed = -2 };

    enum Event { EventInit = 1, EventEvaluate = 2, EventReleaseAll = 3, EventShutdown = 4 };

    // Laid out like Dlss.EvalData in C#
    struct EvalData
    {
        void* color;
        void* depth;
        void* motion;
        void* output;
        int eye;
        int width;
        int height;
        int reset;
        float jitterX;
        float jitterY;
        float mvScaleX;
        float mvScaleY;
        int preset;
        int flags;
        float frameMs;
    };

    struct Eye
    {
        NVSDK_NGX_Handle* handle = nullptr;
        int width = 0, height = 0, preset = -1, flags = -1;
        bool failed = false;
    };

    ID3D11Device* device = nullptr;
    ID3D11DeviceContext* context = nullptr;
    NVSDK_NGX_Parameter* params = nullptr;
    volatile LONG state = StateNone;
    volatile LONG evaluated = 0;
    Eye eyes[2];

    std::mutex logLock;
    std::string logText;
    std::wstring dataPath, dllPath;

    void Log(const std::string& line)
    {
        std::lock_guard<std::mutex> guard(logLock);
        if (logText.size() > 65536) return;
        logText += line;
        if (line.empty() || line.back() != '\n') logText += '\n';
    }

    std::string Hex(unsigned int value)
    {
        char buffer[16];
        sprintf_s(buffer, "0x%08X", value);
        return buffer;
    }

    void NVSDK_CONV NgxLog(const char* message, NVSDK_NGX_Logging_Level, NVSDK_NGX_Feature)
    {
        if (message != nullptr) Log(std::string("NGX: ") + message);
    }

    void ReleaseEye(Eye& eye)
    {
        if (eye.handle != nullptr) NVSDK_NGX_D3D11_ReleaseFeature(eye.handle);
        eye = Eye();
    }

    void Init(void* texture)
    {
        if (state != StateNone) return;
        if (texture == nullptr)
        {
            Log("No texture to find the D3D11 device from");
            state = StateFailed;
            return;
        }
        ID3D11Resource* resource = static_cast<ID3D11Resource*>(texture);
        resource->GetDevice(&device);
        if (device == nullptr)
        {
            Log("No D3D11 device");
            state = StateFailed;
            return;
        }
        device->GetImmediateContext(&context);

        const wchar_t* paths[] = { dllPath.c_str() };
        NVSDK_NGX_FeatureCommonInfo info = {};
        info.PathListInfo.Path = paths;
        info.PathListInfo.Length = dllPath.empty() ? 0 : 1;
        info.LoggingInfo.LoggingCallback = NgxLog;
        info.LoggingInfo.MinimumLoggingLevel = NVSDK_NGX_LOGGING_LEVEL_OFF;
        info.LoggingInfo.DisableOtherLoggingSinks = false;

        NVSDK_NGX_Result result = NVSDK_NGX_D3D11_Init_with_ProjectID(ProjectId, NVSDK_NGX_ENGINE_TYPE_CUSTOM, "DFUVR",
            dataPath.c_str(), device, &info);
        if (NVSDK_NGX_FAILED(result))
        {
            Log("NVSDK_NGX_D3D11_Init failed: " + Hex(result) + " (not an NVIDIA RTX GPU, or the driver is too old)");
            state = StateUnavailable;
            return;
        }
        result = NVSDK_NGX_D3D11_GetCapabilityParameters(&params);
        if (NVSDK_NGX_FAILED(result) || params == nullptr)
        {
            Log("NVSDK_NGX_D3D11_GetCapabilityParameters failed: " + Hex(result));
            state = StateUnavailable;
            return;
        }
        int needsDriver = 0;
        unsigned int minMajor = 0, minMinor = 0;
        if (NVSDK_NGX_SUCCEED(params->Get(NVSDK_NGX_Parameter_SuperSampling_NeedsUpdatedDriver, &needsDriver)) && needsDriver)
        {
            params->Get(NVSDK_NGX_Parameter_SuperSampling_MinDriverVersionMajor, &minMajor);
            params->Get(NVSDK_NGX_Parameter_SuperSampling_MinDriverVersionMinor, &minMinor);
            Log("DLSS needs a newer NVIDIA driver (at least " + std::to_string(minMajor) + "." + std::to_string(minMinor) + ")");
            state = StateUnavailable;
            return;
        }
        int available = 0;
        result = params->Get(NVSDK_NGX_Parameter_SuperSampling_Available, &available);
        if (NVSDK_NGX_FAILED(result) || !available)
        {
            int initResult = 0;
            params->Get(NVSDK_NGX_Parameter_SuperSampling_FeatureInitResult, &initResult);
            Log("DLSS isn't available on this system (init result " + Hex((unsigned int)initResult) +
                "; is nvngx_dlss.dll beside DFUVR_DLSS.dll?)");
            state = StateUnavailable;
            return;
        }
        Log("DLSS ready");
        state = StateReady;
    }

    bool CreateEye(Eye& eye, const EvalData& data)
    {
        ReleaseEye(eye);
        eye.width = data.width;
        eye.height = data.height;
        eye.preset = data.preset;
        eye.flags = data.flags;

        params->Set(NVSDK_NGX_Parameter_FreeMemOnReleaseFeature, 1);
        // Every quality's hint: NGX files a native-resolution feature under UltraQuality, not DLAA
        const char* hints[] = {
            NVSDK_NGX_Parameter_DLSS_Hint_Render_Preset_DLAA, NVSDK_NGX_Parameter_DLSS_Hint_Render_Preset_UltraQuality,
            NVSDK_NGX_Parameter_DLSS_Hint_Render_Preset_Quality, NVSDK_NGX_Parameter_DLSS_Hint_Render_Preset_Balanced,
            NVSDK_NGX_Parameter_DLSS_Hint_Render_Preset_Performance, NVSDK_NGX_Parameter_DLSS_Hint_Render_Preset_UltraPerformance };
        for (const char* hint : hints) params->Set(hint, (unsigned int)data.preset);

        NVSDK_NGX_DLSS_Create_Params create = {};
        create.Feature.InWidth = data.width;
        create.Feature.InHeight = data.height;
        create.Feature.InTargetWidth = data.width;
        create.Feature.InTargetHeight = data.height;
        create.Feature.InPerfQualityValue = NVSDK_NGX_PerfQuality_Value_DLAA;
        create.InFeatureCreateFlags = data.flags;

        NVSDK_NGX_Result result = NGX_D3D11_CREATE_DLSS_EXT(context, &eye.handle, params, &create);
        if (NVSDK_NGX_FAILED(result) || eye.handle == nullptr)
        {
            Log("DLSS feature for eye " + std::to_string(data.eye) + " (" + std::to_string(data.width) + "x" +
                std::to_string(data.height) + ") failed: " + Hex(result));
            eye.handle = nullptr;
            eye.failed = true;
            state = StateFailed;
            return false;
        }
        Log("DLSS feature for eye " + std::to_string(data.eye) + ": " + std::to_string(data.width) + "x" +
            std::to_string(data.height) + ", preset " + std::to_string(data.preset) + ", flags " + Hex(data.flags));
        return true;
    }

    // Leaves the frame un-anti-aliased rather than black or stale when DLSS can't run
    void PassThrough(const EvalData& data)
    {
        if (context != nullptr && data.color != nullptr && data.output != nullptr)
            context->CopyResource(static_cast<ID3D11Resource*>(data.output), static_cast<ID3D11Resource*>(data.color));
    }

    void Evaluate(const EvalData* data)
    {
        if (data == nullptr || data->eye < 0 || data->eye > 1) return;
        if (state != StateReady)
        {
            PassThrough(*data);
            return;
        }
        Eye& eye = eyes[data->eye];
        bool created = false;
        if (eye.handle == nullptr || eye.width != data->width || eye.height != data->height ||
            eye.preset != data->preset || eye.flags != data->flags)
        {
            if (eye.failed && eye.width == data->width && eye.height == data->height) { PassThrough(*data); return; }
            if (!CreateEye(eye, *data)) { PassThrough(*data); return; }
            created = true;
        }

        NVSDK_NGX_D3D11_DLSS_Eval_Params eval = {};
        eval.Feature.pInColor = static_cast<ID3D11Resource*>(data->color);
        eval.Feature.pInOutput = static_cast<ID3D11Resource*>(data->output);
        eval.pInDepth = static_cast<ID3D11Resource*>(data->depth);
        eval.pInMotionVectors = static_cast<ID3D11Resource*>(data->motion);
        eval.InJitterOffsetX = data->jitterX;
        eval.InJitterOffsetY = data->jitterY;
        eval.InRenderSubrectDimensions.Width = data->width;
        eval.InRenderSubrectDimensions.Height = data->height;
        eval.InReset = data->reset || created ? 1 : 0;
        eval.InMVScaleX = data->mvScaleX;
        eval.InMVScaleY = data->mvScaleY;
        eval.InFrameTimeDeltaInMsec = data->frameMs;

        NVSDK_NGX_Result result = NGX_D3D11_EVALUATE_DLSS_EXT(context, eye.handle, params, &eval);
        if (NVSDK_NGX_FAILED(result))
        {
            Log("DLSS evaluate for eye " + std::to_string(data->eye) + " failed: " + Hex(result));
            state = StateFailed;
            PassThrough(*data);
            return;
        }
        InterlockedIncrement(&evaluated);
    }

    void ReleaseAll()
    {
        for (Eye& eye : eyes) ReleaseEye(eye);
    }

    void Shutdown()
    {
        ReleaseAll();
        if (device != nullptr && state != StateNone) NVSDK_NGX_D3D11_Shutdown1(device);
        params = nullptr;
        if (context != nullptr) { context->Release(); context = nullptr; }
        if (device != nullptr) { device->Release(); device = nullptr; }
        state = StateNone;
    }

    void __stdcall OnRenderEvent(int eventId, void* data)
    {
        __try
        {
            switch (eventId)
            {
            case EventInit: Init(data); break;
            case EventEvaluate: Evaluate(static_cast<const EvalData*>(data)); break;
            case EventReleaseAll: ReleaseAll(); break;
            case EventShutdown: Shutdown(); break;
            }
        }
        __except (EXCEPTION_EXECUTE_HANDLER)
        {
            state = StateFailed;
        }
    }
}

// The callback for CommandBuffer.IssuePluginEventAndData
EXPORT void* DLSS_GetRenderEventFunc()
{
    return (void*)OnRenderEvent;
}

// Called on the main thread before the init event: NGX's writable data folder and the folder with nvngx_dlss.dll
EXPORT void DLSS_SetPaths(const wchar_t* data, const wchar_t* dll)
{
    dataPath = data != nullptr ? data : L"";
    dllPath = dll != nullptr ? dll : L"";
}

// StateNone, StateReady, StateUnavailable or StateFailed
EXPORT int DLSS_State()
{
    return state;
}

// Successful evaluations so far (for the log)
EXPORT int DLSS_Evaluated()
{
    return evaluated;
}

// Lets the C# side try again after a failure (features are recreated on the next evaluation)
EXPORT void DLSS_ClearFailure()
{
    if (state == StateFailed && params != nullptr) state = StateReady;
    for (Eye& eye : eyes) eye.failed = false;
}

// Copies pending log lines (UTF-8) into buffer and clears them; returns the bytes written
EXPORT int DLSS_ReadLog(char* buffer, int size)
{
    std::lock_guard<std::mutex> guard(logLock);
    if (buffer == nullptr || size <= 1 || logText.empty()) return 0;
    int count = (int)logText.size() < size - 1 ? (int)logText.size() : size - 1;
    memcpy(buffer, logText.data(), count);
    buffer[count] = 0;
    logText.erase(0, count);
    return count;
}
