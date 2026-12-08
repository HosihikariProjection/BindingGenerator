# Emits the IR the player-chain and command surface is built from.
#
# `Player` reaches `Actor` through `Mob`; leaving `Mob.h` out breaks the cast walker at an
# unknown declaration and no actor-to-player downcast is emitted (the command origin exposes
# its entity as an `Actor`). Keep every transitive base header in the set.
param(
    [string]$Output = "artifacts/llapi-26614-player-ir",
    [string]$LeviLaminaRoot = ""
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
    'src/common/common/mc/server/commands/CommandOutputMessage.h'
)
Push-Location $PSScriptRoot
try {
    & ./run-ll-full.ps1 -Output $Output -ExtraFilter $Headers -LeviLaminaRoot $LeviLaminaRoot
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
