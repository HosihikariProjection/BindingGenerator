param(
    [Parameter(Mandatory = $true)]
    [string]$ShimDirectory,
    [Parameter(Mandatory = $true)]
    [string]$OutputDll,
    [string]$LlvmRoot = "$env:LOCALAPPDATA\Temp\hosihikari-llvm\clang+llvm-23.1.0-x86_64-pc-windows-msvc",
    [string]$EndstoneRoot = "",
    [string]$EndstoneDepsRoot = "",
    [string[]]$AdditionalIncludePath = @(),
    [string[]]$AdditionalSource = @()
)
if ([string]::IsNullOrWhiteSpace($EndstoneRoot)) {
    $EndstoneRoot = Join-Path $PSScriptRoot "..\..\Third\Endstone"
}

$ErrorActionPreference = "Stop"

$GeneratorRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ShimDirectory = (Resolve-Path $ShimDirectory).Path
$OutputDll = [System.IO.Path]::GetFullPath($OutputDll)
$EndstoneRoot = (Resolve-Path $EndstoneRoot).Path
if ([string]::IsNullOrWhiteSpace($EndstoneDepsRoot)) {
    $EndstoneDepsRoot = Join-Path $GeneratorRoot "artifacts\endstone-deps"
}
$EndstoneDepsRoot = (Resolve-Path $EndstoneDepsRoot).Path
$IncludeRoot = Join-Path $EndstoneRoot "include"
$GeneratedRoot = Join-Path $GeneratorRoot "artifacts\endstone-generated\include"
New-Item -ItemType Directory -Force -Path (Split-Path $OutputDll -Parent) | Out-Null

# The generated unit includes endstone/core/server.h for the command-map field; that pulls
# the core tree and a set of header-only dependencies the public API never names.
$Deps = [ordered]@{
    boost           = "boost\boost_1_91_0"
    glm             = "glm\glm-1.0.3"
    gsl             = "gsl\GSL-4.2.2\include"
    entt            = "entt\entt-3.16.0\src"
    cpptrace        = "cpptrace\cpptrace-1.0.4\include"
    concurrentqueue = "concurrentqueue\concurrentqueue-1.0.4"
    raknet          = "raknet\RakNet-1a169895a900c9fc4841c556e16514182b75faf8\Source"
}
$DepsDelete = "run frontend/fetch-endstone-deps.ps1 first"
foreach ($entry in $Deps.GetEnumerator()) {
    if (-not (Test-Path (Join-Path $EndstoneDepsRoot $entry.Value))) {
        throw "$DepsDelete; missing $($entry.Key) under $EndstoneDepsRoot"
    }
}
if (-not (Test-Path (Join-Path $EndstoneRoot "src\endstone\core\server.h"))) {
    throw "$EndstoneRoot carries no Endstone core sources (src/endstone/core/server.h)."
}

$Source = Join-Path $ShimDirectory "binding_table.cpp"
if (-not (Test-Path $Source)) {
    throw "binding_table.cpp was not found under $ShimDirectory."
}

$ExpectedLite = Get-ChildItem "$env:LOCALAPPDATA\.xmake\packages\e\expected-lite" -Recurse -Filter expected.hpp -ErrorAction SilentlyContinue |
    Select-Object -First 1
if (-not $ExpectedLite) { throw "expected-lite headers were not found." }
$Nlohmann = Get-ChildItem "$env:LOCALAPPDATA\.xmake\packages\n\nlohmann_json" -Recurse -Filter json.hpp -ErrorAction SilentlyContinue |
    Select-Object -First 1
if (-not $Nlohmann) { throw "nlohmann_json headers were not found." }

$VsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$VsRoot = & $VsWhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $VsRoot) { throw "Visual Studio with the C++ toolchain was not found." }

$Msvc = Get-ChildItem (Join-Path $VsRoot "VC\Tools\MSVC") | Sort-Object Name | Select-Object -Last 1
$SdkRoot = "C:\Program Files (x86)\Windows Kits\10\Include"
$Sdk = Get-ChildItem $SdkRoot | Sort-Object Name | Select-Object -Last 1

$Args = @(
    "/std:c++20",
    "/EHsc",
    "/DNOMINMAX",
    "/DWIN32_LEAN_AND_MEAN",
    "/D_AMD64_",
    "/DENTT_SPARSE_PAGE=2048",
    "/DENTT_NO_MIXIN",
    "/I", $IncludeRoot,
    "/I", (Join-Path $IncludeRoot "endstone"),
    "/I", (Join-Path $EndstoneRoot "src"),
    "/I", $GeneratedRoot,
    "/I", (Split-Path (Split-Path $ExpectedLite.FullName -Parent) -Parent),
    "/I", (Split-Path (Split-Path $Nlohmann.FullName -Parent) -Parent),
    "/imsvc", (Join-Path $Msvc.FullName "include"),
    "/imsvc", (Join-Path $SdkRoot "$($Sdk.Name)\ucrt"),
    "/imsvc", (Join-Path $SdkRoot "$($Sdk.Name)\shared"),
    "/imsvc", (Join-Path $SdkRoot "$($Sdk.Name)\um"),
    "/MD",
    "/LD",
    $Source
)

# Hand-written units compiled beside the generated table (for example a detour bridge).
foreach ($extra in $AdditionalSource) {
    if ([string]::IsNullOrWhiteSpace($extra)) { continue }
    $resolvedExtra = (Resolve-Path $extra -ErrorAction Stop).Path
    if (-not (Test-Path $resolvedExtra -PathType Leaf)) {
        throw "Additional source was not found: $extra"
    }
    $Args += $resolvedExtra
}
$Args += "/Fe:$OutputDll"

foreach ($entry in $Deps.GetEnumerator()) {
    $Args += @("/I", (Join-Path $EndstoneDepsRoot $entry.Value))
}

foreach ($include in $AdditionalIncludePath) {
    $Args += @("/I", (Resolve-Path $include).Path)
}

$ClangCl = Join-Path $LlvmRoot "bin\clang-cl.exe"
& $ClangCl @Args
if ($LASTEXITCODE -ne 0) {
    throw "clang-cl exited with $LASTEXITCODE"
}

Write-Output "Built $OutputDll"
