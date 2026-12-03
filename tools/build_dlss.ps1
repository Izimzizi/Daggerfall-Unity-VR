# Builds native/DFUVR_DLSS into native/bin/DFUVR_DLSS (git-ignored) with nvngx_dlss.dll beside it, ready to copy
# to <game>/BepInEx/plugins/DFUVR_DLSS/. Fetches NVIDIA's DLSS SDK first (tools/fetch_dlss_sdk.ps1).
# Needs Visual Studio (or its Build Tools) with the C++ x64 tools. Run from the repo root.
$ErrorActionPreference = "Stop"
& "$PSScriptRoot/fetch_dlss_sdk.ps1"

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw "Visual Studio with the C++ x64 tools wasn't found" }
$vcvars = Join-Path $vs "VC\Auxiliary\Build\vcvars64.bat"

$root = (Resolve-Path "$PSScriptRoot/..").Path
$src = Join-Path $root "native\DFUVR_DLSS\DFUVR_DLSS.cpp"
$sdk = Join-Path $root "native\sdk"
$out = Join-Path $root "native\bin\DFUVR_DLSS"
$obj = Join-Path $root "native\bin\obj"
New-Item -ItemType Directory -Force $out, $obj | Out-Null

$cl = "cl /nologo /O2 /MT /EHsc /std:c++17 /W3 /LD /DNDEBUG " +
      "/I`"$sdk\include`" /Fo`"$obj\\`" `"$src`" " +
      "/link /OUT:`"$out\DFUVR_DLSS.dll`" /IMPLIB:`"$obj\DFUVR_DLSS.lib`" " +
      "`"$sdk\lib\Windows_x86_64\x64\nvsdk_ngx_s.lib`" d3d11.lib dxgi.lib advapi32.lib user32.lib shell32.lib ole32.lib version.lib"
cmd /c "`"$vcvars`" >nul && $cl"
if ($LASTEXITCODE -ne 0) { throw "cl failed ($LASTEXITCODE)" }

Copy-Item "$sdk\lib\Windows_x86_64\rel\nvngx_dlss.dll" $out -Force
Copy-Item "$sdk\LICENSE.txt" (Join-Path $out "NVIDIA_RTX_SDKs_LICENSE.txt") -Force
Write-Host "Built $out"
