# Emits the IR the player-chain and command surface is built from.
#
# `Player` reaches `Actor` through `Mob`; leaving `Mob.h` out breaks the cast walker at an
# unknown declaration and no actor-to-player downcast is emitted (the command origin exposes
# its entity as an `Actor`). Keep every transitive base header in the set.
param(
    [string]$Output = "artifacts/llapi-26614-player-ir",
    [string]$LeviLaminaRoot = "",
    [string]$LlvmRoot = "$env:LOCALAPPDATA\Temp\hosihikari-llvm\clang+llvm-23.1.0-x86_64-pc-windows-msvc"
)
$Headers = @(
    'src/common/common/mc/server/ServerPlayer.h',
    'src/common/common/mc/world/actor/player/Player.h',
    'src/common/common/mc/world/actor/Mob.h',
    'src/common/common/mc/world/actor/Actor.h',
    'src/common/common/mc/util/NamedMolangScript.h',
    'src/common/common/mc/world/actor/animation/CommonResourceDefinitionMap.h',
    'src/common/common/mc/world/actor/AnimationScriptsDescription.h',
    'src/common/common/mc/server/commands/CommandOrigin.h',
    'src/common/common/mc/server/commands/CommandOutput.h',
    'src/common/common/mc/server/commands/CommandOutputParameter.h',
    'src/common/common/mc/server/commands/CommandOutputMessage.h',
    # Event projection: BlockPos/Vec3 coordinates live in these vector base templates.
    'src/common/common/mc/math/vector/impl/floatN.h',
    'src/common/common/mc/math/vector/impl/intN.h',
    'src/common/common/mc/deps/core/math/Vec3.h',
    'src/common/common/mc/world/level/BlockPos.h',
    # Event projection: command context for ExecuteCommandEvent.
    'src/common/common/mc/server/commands/CommandContext.h',
    # Event projection: block, block source, item stack/actor and damage source fields.
    'src/common/common/mc/world/level/block/Block.h',
    'src/common/common/mc/world/item/ItemStackBase.h',
    'src/common/common/mc/world/item/ItemStack.h',
    'src/common/common/mc/world/actor/item/ItemActor.h',
    'src/common/common/mc/world/actor/ActorDamageSource.h',
    'src/common/common/mc/world/level/BlockSource.h'
)
Push-Location $PSScriptRoot
try {
    & ./run-ll-full.ps1 -Output $Output -ExtraFilter $Headers -LeviLaminaRoot $LeviLaminaRoot -LlvmRoot $LlvmRoot -FlattenAnonymousFields
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
