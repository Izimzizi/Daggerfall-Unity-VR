# Downloads the parts of NVIDIA's DLSS SDK that DFUVR_DLSS needs into native/sdk/ (git-ignored).
# The SDK is under NVIDIA's RTX SDKs licence (native/sdk/LICENSE.txt once fetched), not this repo's MIT
# licence, so it is never committed. Run from the repo root; CI runs it before building the native plugin.
param(
    [string]$Tag = "v310.9.16",
    [string]$Out = "native/sdk"
)
$ErrorActionPreference = "Stop"
$base = "https://raw.githubusercontent.com/NVIDIA/DLSS/$Tag"
$files = @(
    "LICENSE.txt",
    "include/nvsdk_ngx.h",
    "include/nvsdk_ngx_defs.h",
    "include/nvsdk_ngx_params.h",
    "include/nvsdk_ngx_helpers.h",
    "include/nvsdk_ngx_helpers_d3d.h",
    "include/nvsdk_ngx_helpers_cuda.h",
    "lib/Windows_x86_64/x64/nvsdk_ngx_s.lib",
    "lib/Windows_x86_64/rel/nvngx_dlss.dll"
)
$stamp = Join-Path $Out "tag.txt"
if ((Test-Path $stamp) -and ((Get-Content $stamp -Raw).Trim() -eq $Tag)) {
    Write-Host "DLSS SDK $Tag already in $Out"
    exit 0
}
foreach ($f in $files) {
    $dest = Join-Path $Out $f
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Write-Host "Fetching $f"
    Invoke-WebRequest -Uri "$base/$f" -OutFile $dest -UseBasicParsing
}
Set-Content $stamp $Tag
Write-Host "DLSS SDK $Tag fetched into $Out"
