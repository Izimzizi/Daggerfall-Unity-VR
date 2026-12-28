using System.IO;
using UnityEditor;
using UnityEngine;

// Builds the DFUVR shader bundle into the mod's AssetBundles folder:
//   Unity.exe -batchmode -quit -projectPath shaders -executeMethod BuildShaders.Build -logFile -
// Only the DFUVR shaders go in; DFU's originals (Assets/DFU) are here for their shadow passes (UsePass).
public static class BuildShaders
{
    const string Bundle = "dfuvrshaders";
    const string Output = "../DFUVR/GameFolderFiles/BepInEx/plugins/AssetBundles";

    [MenuItem("DFUVR/Build Shader Bundle")]
    public static void Build()
    {
        string[] shaders =
        {
            "Assets/DFUVR/DFUVR_Billboard.shader",
            "Assets/DFUVR/DFUVR_BillboardBatch.shader",
            "Assets/DFUVR/DFUVR_BillboardBatchNoShadows.shader",
            "Assets/DFUVR/DFUVR_UIDepth.shader",
            "Assets/DFUVR/DFUVR_SolidUI.shader",
            "Assets/DFUVR/DFUVR_Hologram.shader",
            "Assets/DFUVR/DFUVR_HologramGround.shader",
            "Assets/DFUVR/DFUVR_HologramBeam.shader",
            "Assets/DFUVR/DFUVR_HologramGlow.shader",
            "Assets/DFUVR/DFUVR_HologramShell.shader",
            "Assets/DFUVR/DFUVR_ConsoleStone.shader",
            "Assets/DFUVR/DFUVR_Chalk.shader",
        };
        string temp = Path.Combine(Path.GetTempPath(), "DFUVRShaderBundle");
        Directory.CreateDirectory(temp);
        var build = new AssetBundleBuild { assetBundleName = Bundle, assetNames = shaders };
        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(temp, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle,
            BuildTarget.StandaloneWindows64);
        if (manifest == null) throw new System.Exception("Shader bundle build failed");
        Directory.CreateDirectory(Output);
        File.Copy(Path.Combine(temp, Bundle), Path.Combine(Output, Bundle), true);
        Debug.Log("DFUVR shader bundle written to " + Path.GetFullPath(Path.Combine(Output, Bundle)));
    }
}
