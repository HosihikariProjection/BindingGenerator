# Fetches the pinned Endstone core-header dependencies into a stable tree.
# The generated endstone translation unit includes endstone/core/server.h, which in turn
# needs these headers; none of them are exported by the public API.
# Re-entrant: each dependency carries a marker with its pin and is skipped when present.
param(
    [string]$Destination = (Join-Path $PSScriptRoot "..\artifacts\endstone-deps")
)

$ErrorActionPreference = "Stop"
$Destination = [System.IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

function Fetch([string]$Name, [string]$Pin, [string]$Url, [scriptblock]$Validate) {
    $marker = Join-Path $Destination "$Name\.pin"
    if ((Test-Path $marker) -and ((Get-Content -Raw $marker).Trim() -eq $Pin)) {
        Write-Output "  $Name $Pin cached"
        return
    }
    $root = Join-Path $Destination $Name
    if (Test-Path $root) { Remove-Item $root -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    $path = ($Url -split '\?')[0]
    $extension = if ($path.EndsWith(".tar.gz")) { ".tar.gz" } else { [System.IO.Path]::GetExtension($path) }
    $archive = Join-Path $env:TEMP "endstone-dep-$Name-$([guid]::NewGuid().ToString('N'))$extension"
    try {
        # A runner has handed back cleanly-terminated but truncated archives; list the archive
        # first and re-download whenever it does not read back, which a truncation always makes
        # it fail. --retry-all-errors extends curl's retries to those transfers.
        $fetched = $false
        for ($attempt = 1; $attempt -le 3 -and -not $fetched; $attempt++) {
            & curl.exe -fsSL --retry 3 --retry-all-errors --max-time 600 -o $archive $Url
            if ($LASTEXITCODE -ne 0) { Write-Output "  $Name download attempt $attempt failed"; continue }
            & "$env:SystemRoot\System32\tar.exe" -tf $archive 1> $null
            if ($LASTEXITCODE -eq 0) { $fetched = $true; break }
            Write-Output "  $Name archive unreadable (attempt $attempt, $((Get-Item $archive).Length) bytes)"
        }
        if (-not $fetched) { throw "downloading $Name from $Url failed" }
        # bsdtar extracts the archives wherever they were produced; Expand-Archive trips over
        # the relative spellings upstream uses. The Windows copy is named explicitly because a
        # Git for Windows install can shadow `tar` with GNU tar, which cannot read zip.
        & "$env:SystemRoot\System32\tar.exe" -xf $archive -C $root
        if ($LASTEXITCODE -ne 0) { throw "extracting $Name failed" }
    }
    finally {
        Remove-Item $archive -Force -ErrorAction SilentlyContinue
    }
    & $Validate $root
    Set-Content -Path $marker -Value $Pin -Encoding ASCII
    Write-Output "  $Name $Pin fetched"
}

# boost archives keep one nested version directory. tar.gz over the equally offered .zip:
# smaller, and the stream's gzip CRC makes a damaged transfer fail the listing check.
Fetch "boost" "1.91.0" "https://archives.boost.io/release/1.91.0/source/boost_1_91_0.tar.gz" {
    param($root)
    if (-not (Test-Path (Join-Path $root "boost_1_91_0\boost\version.hpp"))) {
        throw "boost extract looks incomplete"
    }
}

Fetch "glm" "1.0.3" "https://github.com/g-truc/glm/archive/refs/tags/1.0.3.zip" {
    param($root)
    if (-not (Test-Path (Join-Path $root "glm-1.0.3\glm\glm.hpp"))) { throw "glm extract looks incomplete" }
}

Fetch "gsl" "4.2.2" "https://github.com/microsoft/GSL/archive/refs/tags/v4.2.2.zip" {
    param($root)
    if (-not (Test-Path (Join-Path $root "GSL-4.2.2\include\gsl\gsl"))) { throw "gsl extract looks incomplete" }
}

# entt 3.16 is the pin; the xmake store often carries 4.0.0, which fails the traits asserts.
Fetch "entt" "3.16.0" "https://github.com/skypjack/entt/archive/refs/tags/v3.16.0.zip" {
    param($root)
    $config = Join-Path $root "entt-3.16.0\src\entt\config\version.h"
    if (-not (Test-Path $config)) { throw "entt extract looks incomplete" }
    $version_text = Get-Content -Raw $config
    # The header spells the numbers as separate macros, not as a dotted string.
    if ($version_text -notmatch 'ENTT_VERSION_MAJOR 3\b' -or $version_text -notmatch 'ENTT_VERSION_MINOR 16\b') {
        throw "entt is not 3.16.0"
    }
}

Fetch "cpptrace" "1.0.4" "https://github.com/jeremy-rifkin/cpptrace/archive/refs/tags/v1.0.4.zip" {
    param($root)
    if (-not (Test-Path (Join-Path $root "cpptrace-1.0.4\include\cpptrace\cpptrace.hpp"))) {
        throw "cpptrace extract looks incomplete"
    }
}

Fetch "concurrentqueue" "1.0.4" "https://github.com/cameron314/concurrentqueue/archive/refs/tags/v1.0.4.zip" {
    param($root)
    # Endstone includes <moodycamel/…>; the upstream flat headers are re-rooted to match the
    # package layout the carrier's build uses.
    $moody = Join-Path $root "concurrentqueue-1.0.4\moodycamel"
    New-Item -ItemType Directory -Force -Path $moody | Out-Null
    foreach ($file in "concurrentqueue.h", "blockingconcurrentqueue.h", "lightweightsemaphore.h") {
        Move-Item (Join-Path $root "concurrentqueue-1.0.4\$file") (Join-Path $moody $file) -Force
    }
    if (-not (Test-Path (Join-Path $moody "blockingconcurrentqueue.h"))) {
        throw "concurrentqueue extract looks incomplete"
    }
}

# RakNet joined upstream as a plain source snapshot (headers only; no conan patching).
Fetch "raknet" "1a169895a900c9fc4841c556e16514182b75faf8" `
    "https://codeload.github.com/facebookarchive/RakNet/zip/1a169895a900c9fc4841c556e16514182b75faf8" {
    param($root)
    if (-not (Test-Path (Join-Path $root "RakNet-1a169895a900c9fc4841c556e16514182b75faf8\Source\RakNetTypes.h"))) {
        throw "RakNet extract looks incomplete"
    }
}

Write-Output "endstone deps are ready in $Destination"
