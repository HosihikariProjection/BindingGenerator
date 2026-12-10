param(
    [string]$LeviLaminaRoot = "",
    [string]$EnttRoot = "",
    [string]$Output = "artifacts/levi-1.21.3-header-ir",
    [string]$LlvmRoot = "$env:LOCALAPPDATA\Temp\hosihikari-llvm\clang+llvm-23.1.0-x86_64-pc-windows-msvc",
    [string[]]$AdditionalIncludePath = @(),
    [string[]]$ExternalRoot = @(),
    [string]$HeaderList = "",
    [string]$AppendSource = "",
    [string]$SourceRoot = "",
    [string]$ServerSourceRoot = "",
    [string]$ClientSourceRoot = "",
    [switch]$UseCompileCommands,
    [switch]$EmitMangledNames,
    [switch]$EmitImplicitDestructors,
    [switch]$EmitVTableIndices,
    [switch]$SkipBuild
)
if ([string]::IsNullOrWhiteSpace($LeviLaminaRoot)) {
    $LeviLaminaRoot = Join-Path $PSScriptRoot "..\..\Third\LiteLoaderBDS"
}

$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$LeviLaminaRoot = (Resolve-Path $LeviLaminaRoot).Path
if ([string]::IsNullOrWhiteSpace($EnttRoot)) {
    # The carrier builds against the xmake entt package; a hard-coded unpack directory goes
    # stale as soon as the package store is cleaned. Take the installed package that carries
    # the headers, highest version first.
    $EnttCandidates = @(Get-ChildItem "$env:LOCALAPPDATA\.xmake\packages\e\entt" -Directory -ErrorAction SilentlyContinue |
        ForEach-Object {
            $Include = Get-ChildItem $_.FullName -Recurse -Directory -Filter "include" -ErrorAction SilentlyContinue |
                Where-Object { Test-Path (Join-Path $_.FullName "entt\entt.hpp") } |
                Select-Object -First 1
            if ($Include) {
                $Segments = [regex]::Matches($_.FullName, '\d+') | ForEach-Object { ([int]$_.Value).ToString('D6') }
                [pscustomobject]@{ Path = $Include.FullName; Version = ($Segments -join '.') }
            }
        } |
        Sort-Object { $_.Version })
    if ($EnttCandidates.Count -eq 0) {
        throw "no installed entt package carries entt/entt.hpp; pass -EnttRoot explicitly."
    }
    $EnttRoot = $EnttCandidates[-1].Path
}
$EnttRoot = (Resolve-Path $EnttRoot).Path
$Output = if ([System.IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $RepoRoot $Output }
# Since v26.60.13 the carrier splits its trees per side: shared headers live under
# src/common/common and server-only ones under src/server/common, instead of src and
# src-server. Auto-detect so both layouts keep working.
if ([string]::IsNullOrWhiteSpace($SourceRoot)) {
    $SourceRoot = if (Test-Path (Join-Path $LeviLaminaRoot "src\common\common")) {
        Join-Path $LeviLaminaRoot "src\common\common"
    } else {
        Join-Path $LeviLaminaRoot "src"
    }
}
$SourceRoot = (Resolve-Path $SourceRoot).Path
if ([string]::IsNullOrWhiteSpace($ServerSourceRoot)) {
    $ServerSourceRoot = if (Test-Path (Join-Path $LeviLaminaRoot "src\server\common")) {
        Join-Path $LeviLaminaRoot "src\server\common"
    } else {
        Join-Path $LeviLaminaRoot "src-server"
    }
}
$ServerSourceRoot = (Resolve-Path $ServerSourceRoot).Path
if ([string]::IsNullOrWhiteSpace($ClientSourceRoot)) {
    $ClientSourceRoot = if (Test-Path (Join-Path $LeviLaminaRoot "src\client\common")) {
        Join-Path $LeviLaminaRoot "src\client\common"
    } else {
        Join-Path $LeviLaminaRoot "src-client"
    }
}
$ClientSourceRoot = if (Test-Path $ClientSourceRoot) { (Resolve-Path $ClientSourceRoot).Path } else { "" }

$Headers = @(
    "mc/world/actor/Actor.h",
    "mc/world/actor/Mob.h",
    "mc/world/actor/player/Player.h",
    "mc/world/level/dimension/Dimension.h",
    "mc/world/level/block/Block.h",
    "mc/world/item/Item.h",
    "mc/world/Container.h",
    "mc/math/Vec3.h",
    "mc/world/level/BlockPos.h",
    "mc/world/level/ChunkPos.h",
    "mc/world/level/BlockSource.h",
    "mc/world/level/Level.h",
    "mc/world/item/registry/ItemStack.h",
    "mc/world/item/registry/ItemRegistryRef.h",
    "mc/world/phys/AABB.h",
    "mc/network/packet/ActorLink.h",
    "mc/world/ActorUniqueID.h",
    "mc/world/ActorRuntimeID.h",
    "mc/world/effect/MobEffectInstance.h",
    "mc/world/actor/DistanceSortedActor.h",
    "mc/world/item/ItemDescriptor.h",
    "mc/math/Vec2.h",
    "mc/common/Brightness.h",
    "mc/common/BrightnessPair.h",
    "mc/deps/core/data/InterpolationPair.h",
    "mc/world/level/LevelSeed64.h",
    "mc/deps/core/mce/Color.h",
    "mc/enums/PlatformType.h",
    "mc/enums/ARVRPlatform.h",
    "mc/enums/AppFocusState.h",
    "mc/enums/OsVersion.h",
    "mc/enums/DeviceSunsetTier.h",
    "mc/enums/UIScalingRules.h",
    "mc/enums/VRControllerType.h",
    "mc/network/NetworkConnectionType.h",
    "mc/deps/core/secure_storage/SecureStorageKey.h",
    "mc/nbt/CompoundTag.h",
    "mc/nbt/ListTag.h",
    "mc/deps/core/secure_storage/SecureStorage.h",
    "mc/world/level/LevelStorageManager.h",
    "mc/deps/core/common/bedrock/PlatformRuntimeInfo.h",
    "mc/world/level/pathfinder/Path.h",
    "mc/world/events/EventResult.h",
    "mc/world/item/ItemInstance.h",
    "mc/common/wrapper/WeakPtr.h",
    "mc/common/wrapper/InteractionResult.h",
    "mc/world/inventory/simulation/ContainerValidationResult.h",
    "mc/world/item/ResolvedItemIconInfo.h",
    "mc/deps/core/sem_ver/SemVersion.h",
    "mc/network/packet/UpdateTradePacket.h",
    "mc/world/actor/ActorDefinitionIdentifier.h",
    "mc/world/level/ChunkLocalHeight.h",
    "mc/enums/TransportLayer.h",
    "mc/world/level/LevelSettings.h",
    "mc/world/level/block/BlockDescriptor.h",
    "mc/util/ExpressionNode.h",
    "mc/world/item/components/ItemContext.h",
    "mc/world/level/storage/LevelData.h",
    "mc/world/item/crafting/MerchantRecipe.h",
    "mc/world/level/biome/MobSpawnRules.h",
    "mc/entity/components/ProjectileComponent.h",
    "mc/math/Random.h",
    "mc/server/commands/VirtualCommandOrigin.h",
    "mc/world/item/enchanting/Enchant.h",
    "mc/enums/SignTextSide.h",
    "mc/world/level/chunk/SubChunkLightIndex.h",
    "mc/enums/connection/DisconnectFailReason.h",
    "mc/world/item/alchemy/Potion.h",
    "mc/common/DBHelpers.h",
    "mc/world/level/storage/GameRuleId.h",
    "mc/enums/edu/Role.h",
    "mc/events/IMinecraftEventing.h",
    "mc/resources/PackType.h",
    "mc/scripting/modules/minecraft/ScriptModuleMinecraft.h",
    "mc/enums/DwellerRole.h",
    "mc/client/network/realms/RealmsPurchaseIntent.h",
    "mc/server/sim/LookDuration.h",
    "mc/enums/FullscreenMode.h",
    "mc/world/level/chunk/ChunkSource.h",
    "mc/world/Facing.h",
    "mc/world/actor/ActorDamageSource.h",
    "mc/enums/PurchasePath.h",
    "mc/enums/HardcodedSpawnAreaType.h",
    "mc/client/network/realms/RealmId.h",
    "mc/events/MinecraftEventing.h"
)
# The 1.21.3 supplement list lives in headers/mc-1.21.3.txt so layout headers can grow
# without editing this script.
if ([string]::IsNullOrWhiteSpace($HeaderList)) {
    $HeaderList = Join-Path $PSScriptRoot "headers/mc-1.21.3.txt"
}
if (-not [string]::IsNullOrWhiteSpace($HeaderList)) {
    $HeaderListPath = (Resolve-Path $HeaderList).Path
    $Headers = Get-Content $HeaderListPath |
        ForEach-Object { $_.Trim() } |
        Where-Object { $_ -ne "" -and -not $_.StartsWith("#") }
}
foreach ($header in $Headers) {
    # A hinted header can live on any of the per-side roots; the compiler gets all of them on
    # the include path, so the check must accept the same breadth or it refuses valid names.
    if (
        -not (
            (Test-Path (Join-Path $SourceRoot $header)) -or
            (Test-Path (Join-Path $ServerSourceRoot $header)) -or
            ($ClientSourceRoot -and (Test-Path (Join-Path $ClientSourceRoot $header)))
        )
    ) {
        throw "LeviLamina header was not found: $header"
    }
}
if (-not (Test-Path (Join-Path $EnttRoot "entt/entt.hpp"))) {
    throw "pinned entt headers were not found under $EnttRoot."
}

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot "build.ps1") -LlvmRoot $LlvmRoot
}

$Frontend = Join-Path $RepoRoot "build\frontend\Release\hosihikari-ir-frontend.exe"
if (-not (Test-Path $Frontend)) {
    throw "IR frontend was not built: $Frontend"
}

$Umbrella = Join-Path $Output "umbrella.hpp"
New-Item -ItemType Directory -Force -Path $Output | Out-Null
# CommandOutput.h uses fmt::format_string without including fmt itself; the game's build
# supplies it through its precompiled header, so provide it from the umbrella instead.
$UmbrellaPrelude = @("#include <fmt/format.h>", "#include <fmt/args.h>")
# Definition headers whose types a later-sorted header uses only as a forward declaration,
# while destroying or holding them as an implicit member (the same poison the emitter's
# CompletionHeaders hoist exists for — the list order alone cannot rank them).
$UmbrellaPrelude += @(
    "mc/entity/components/camera/aimassist/camera_aim_assist_actor_priority/PriorityData.h",
    "mc/config/player_capabilities/ISharedData.h",
    "mc/scripting/commands/ScriptCommandOutput.h",
    "mc/world/events/PlayerCraftRecipeAfterEvent.h",
    "mc/world/events/PlayerCursorItemGrabEvent.h",
    "mc/world/events/PlayerCursorItemReleaseEvent.h",
    "mc/world/level/biome/serialization/BiomeDefinitionData.h",
    "mc/deps/cereal/ComponentStorageSentinelType.h",
    # Every element a listed EventVariantImpl base holds as a const type. The base headers
    # forward-declare their elements and instantiate the variant at the class definition, so
    # an element definition that only arrives later in the list poisons the variant.
    "mc/world/events/ActorAnimationChangedEvent.h",
    "mc/world/events/ActorBeforeAcquireItemEvent.h",
    "mc/world/events/ActorBeforeHealEvent.h",
    "mc/world/events/ActorBeforeHurtEvent.h",
    "mc/world/events/ActorHealEvent.h",
    "mc/world/events/ActorItemEventAfterDroppedItem.h",
    "mc/world/events/ActorItemEventBeforeDroppedItem.h",
    "mc/world/events/ActorPlacedItemEvent.h",
    "mc/world/events/ActorUpgradeEndedEvent.h",
    "mc/world/events/ActorUpgradeStartedEvent.h",
    "mc/world/events/ActorUpgradeTriggeredEvent.h",
    "mc/world/events/BeforeMountTamingEvent.h",
    "mc/world/events/BeforeTamingEvent.h",
    "mc/world/events/BlockRandomTickEvent.h",
    "mc/world/events/CraftUpdateResultItemClientEvent.h",
    "mc/world/events/IncomingPacketEvent.h",
    "mc/world/events/LevelBroadcastEvent.h",
    "mc/world/events/LevelDayCycleEvent.h",
    "mc/world/events/LevelGameRuleChangeEvent.h",
    "mc/world/events/LevelStartLeaveGameEvent.h",
    "mc/world/events/LevelTickingAreaFinishedLoadingEvent.h",
    "mc/world/events/LevelWeatherChangedEvent.h",
    "mc/world/events/OutgoingPacketEvent.h",
    "mc/world/events/PlayerCloseContainerEvent.h",
    "mc/world/events/PlayerClosedContainerEvent.h",
    "mc/world/events/PlayerDataDrivenScreenClosedEvent.h",
    "mc/world/events/PlayerEmoteEvent.h",
    "mc/world/events/PlayerHasInvalidContainerEvent.h",
    "mc/world/events/PlayerHotbarSelectedSlotChangeEvent.h",
    "mc/world/events/PlayerInputModeChangeEvent.h",
    "mc/world/events/PlayerInventoryItemChangeEvent.h",
    "mc/world/events/PlayerItemAttackEntityBeforeEvent.h",
    "mc/world/events/PlayerMeCommandEvent.h",
    "mc/world/events/PlayerOpenedContainerEvent.h",
    "mc/world/events/PlayerScriptInputEvent.h",
    "mc/world/events/PlayerSelectedItemChangedEvent.h",
    "mc/world/events/PlayerSleepStateChangeEvent.h",
    "mc/world/events/PlayerStopLoadingEvent.h",
    "mc/world/events/PlayerSwingStartEvent.h",
    "mc/world/events/PlayerTellCommandEvent.h",
    "mc/world/events/PlayerTellRawCommandEvent.h",
    "mc/world/events/PlayerTitleCommandEvent.h",
    "mc/world/events/PlayerTitleRawCommandEvent.h",
    "mc/world/events/PlayerViewPerspectiveChangedEvent.h",
    "mc/world/events/ScreenSizeChangedEvent.h",
    "mc/world/events/ScriptModuleShutdownEvent.h",
    "mc/world/events/ScriptModuleStartupEvent.h",
    "mc/world/events/ScriptingWorldInitializeEvent.h",
    "mc/world/events/ShapedRecipeTriggeredEvent.h",
    "mc/world/events/TamingEvent.h",
    "mc/world/events/WorldClockRestartEvent.h"
) | ForEach-Object { "#include `"$_`"" }
$UmbrellaText = ($UmbrellaPrelude + ($Headers | ForEach-Object { "#include `"$_`"" })) -join "`n"
if (-not [string]::IsNullOrWhiteSpace($AppendSource)) {
    $UmbrellaText += "`n" + [System.IO.File]::ReadAllText((Resolve-Path $AppendSource).Path)
}
[System.IO.File]::WriteAllText($Umbrella, "$UmbrellaText`n", (New-Object System.Text.UTF8Encoding($false)))

$VsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$VsRoot = & $VsWhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $VsRoot) {
    # The component id is not registered for the preview channel.
    $VsRoot = & $VsWhere -all -prerelease -products * -property installationPath |
        Where-Object { Test-Path (Join-Path $_ "VC\Tools\MSVC") } |
        Select-Object -First 1
}
if (-not $VsRoot) { throw "Visual Studio with the C++ toolchain was not found." }

$Msvc = Get-ChildItem (Join-Path $VsRoot "VC\Tools\MSVC") | Sort-Object Name | Select-Object -Last 1
$SdkRoot = "C:\Program Files (x86)\Windows Kits\10\Include"
$Sdk = Get-ChildItem $SdkRoot | Sort-Object Name | Select-Object -Last 1

$Includes = @("-I", $EnttRoot, "-I", $SourceRoot, "-I", (Join-Path $SourceRoot "mc"),
    "-I", $ServerSourceRoot)
if ($ClientSourceRoot) { $Includes += @("-I", $ClientSourceRoot) }
# The shared xmake store can carry several versions of one package when a sibling project
# installs its own; a stray copy sorts into the path and can shadow the carrier's pin (fmt
# 10 + 11 breaks outright). Resolve every package to the version the carrier's own
# add_requires() names, falling back to the highest installed version only when the store
# lacks the pin.
$CarrierPins = @{}
$CarrierLua = Join-Path $LeviLaminaRoot "xmake.lua"
if (Test-Path $CarrierLua) {
    Select-String -Path $CarrierLua -Pattern 'add_requires\("([^"\s]+)\s+([^"\s]+)"' | ForEach-Object {
        $CarrierPins[$_.Matches[0].Groups[1].Value] = $_.Matches[0].Groups[2].Value
    }
}
$PackageIncludes = @(foreach ($letter in Get-ChildItem "$env:LOCALAPPDATA\.xmake\packages" -Directory -ErrorAction SilentlyContinue) {
    foreach ($package in Get-ChildItem $letter.FullName -Directory -ErrorAction SilentlyContinue) {
        $pinned = $CarrierPins[$package.Name]
        $versions = @(Get-ChildItem $package.FullName -Directory -ErrorAction SilentlyContinue)
        $pick = if ($pinned) {
            $versions | Where-Object { $_.Name -eq $pinned -or $_.Name -like "$pinned+*" } | Select-Object -First 1
        }
        if (-not $pick) {
            $pick = $versions |
                Sort-Object { ([regex]::Matches($_.Name, '\d+') | ForEach-Object { ([int]$_.Value).ToString('D6') }) -join '.' } |
                Select-Object -Last 1
        }
        if (-not $pick) { continue }
        Get-ChildItem $pick.FullName -Recurse -Directory -Filter "include" -ErrorAction SilentlyContinue
    }
})
foreach ($package in $PackageIncludes | Where-Object { $_.FullName -notmatch '\\e\\entt\\' } | Sort-Object FullName -Unique) {
    $Includes += @("-I", $package.FullName)
}
foreach ($include in $AdditionalIncludePath) {
    $Includes += @("-I", (Resolve-Path $include).Path)
}
# The carrier header includes a few packages by bare file name, so their own directory has
# to be on the search path rather than only the package's include root.
foreach ($package in $PackageIncludes) {
    foreach ($nested in @("concurrentqueue", "stb", "magic_enum")) {
        $candidate = Join-Path $package.FullName $nested
        if (Test-Path $candidate) { $Includes += @("-I", $candidate) }
    }
}

if ($UseCompileCommands) {
    $CompileCommandsPath = Join-Path $LeviLaminaRoot "compile_commands.json"
    if (-not (Test-Path $CompileCommandsPath)) {
        throw "compile_commands.json was not found under $LeviLaminaRoot."
    }
    $CompileCommands = Get-Content $CompileCommandsPath -Raw | ConvertFrom-Json
    $Entry = $CompileCommands | Where-Object { $_.file -match 'll[\\/]api' } | Select-Object -First 1
    if (-not $Entry) {
        throw "No ll/api entry found in compile_commands.json."
    }

    $CompilerArgs = @()
    $Raw = @($Entry.arguments)
    for ($i = 0; $i -lt $Raw.Count; $i++) {
        $arg = [string]$Raw[$i]
        if ($i -eq 0) { continue }
        if ($arg -in @("-c", "-MD", "-Zi", "-FS", "-O2", "-Qunused-arguments")) { continue }
        if ($arg -like "-Fd*" -or $arg -like "-Yu*" -or $arg -like "-FI*" -or $arg -like "-Fo*") { continue }
        if ($arg -like "/*") { continue }
        if ($arg -ieq $Entry.file) { continue }
        if ($arg -ieq "-x") {
            $i++
            continue
        }
        if ($arg -like "-std:*") {
            $CompilerArgs += ("-std=" + $arg.Substring(5))
            continue
        }
        $CompilerArgs += $arg
    }

    $CompilerArgs = @("-I", $ServerSourceRoot) + $CompilerArgs
    $CompilerArgs += @(
        "-fms-extensions",
        "-fms-compatibility",
        "-fms-compatibility-version=19.44",
        "-isystem", (Join-Path $Msvc.FullName "include"),
        "-isystem", (Join-Path $SdkRoot "$($Sdk.Name)\ucrt"),
        "-isystem", (Join-Path $SdkRoot "$($Sdk.Name)\shared"),
        "-isystem", (Join-Path $SdkRoot "$($Sdk.Name)\um")
    )
}
else {
    $CompilerArgs = @(
        "-std=c++23",
        "-Dnsel_CONFIG_SELECT_EXPECTED=nsel_EXPECTED_NONSTD",
        "-fms-extensions",
        "-fms-compatibility",
        "-fms-compatibility-version=19.44",
        "-D_WIN64",
        "-D_AMD64_",
        "-DNOMINMAX",
        "-DWIN32_LEAN_AND_MEAN"
    ) + $Includes + @(
        "-isystem", (Join-Path $Msvc.FullName "include"),
        "-isystem", (Join-Path $SdkRoot "$($Sdk.Name)\ucrt"),
        "-isystem", (Join-Path $SdkRoot "$($Sdk.Name)\shared"),
        "-isystem", (Join-Path $SdkRoot "$($Sdk.Name)\um")
    )
}

# A prelude may instantiate header templates with arguments the tree only forward-declares;
# keep parsing past clang's default error limit so the remaining declarations survive.
$CompilerArgs += "-ferror-limit=0"

$FrontendArgs = @(
    "--surface", "bedrock",
    "--output", $Output,
    "--root", $SourceRoot,
    "--filter", (Join-Path $SourceRoot "mc"),
    "--configuration", "win-x64-server",
    "--module", "mc",
    "--source", $Umbrella,
    "--flatten-anonymous-fields"
)
if ($EmitMangledNames) {
    $FrontendArgs += "--emit-mangled-names"
}
if ($EmitImplicitDestructors) {
    $FrontendArgs += "--emit-implicit-destructors"
}
if ($EmitVTableIndices) {
    $FrontendArgs += "--emit-vtable-indices"
}
foreach ($Root in $ExternalRoot) {
    $FrontendArgs += @("--external-root", (Resolve-Path $Root).Path)
}
& $Frontend @FrontendArgs -- @CompilerArgs

if ($LASTEXITCODE -ne 0) {
    throw "IR frontend exited with $LASTEXITCODE"
}

dotnet run --project (Join-Path $RepoRoot "src\Hosihikari.Binding.Generator\Hosihikari.Binding.Generator.csproj") -c Release -- validate-ir "$Output/ir-manifest.json" "$Output"
