# Emits the IR the player-chain and command surface is built from.
#
# `Player` reaches `Actor` through `Mob`; leaving `Mob.h` out breaks the cast walker at an
# unknown declaration and no actor-to-player downcast is emitted (the command origin exposes
# its entity as an `Actor`). Keep every transitive base header in the set.
param(
    [string]$Output = "artifacts/llapi-26612-player-ir"
)
$Headers = @(
    'src/mc/server/ServerPlayer.h',
    'src/mc/world/actor/player/Player.h',
    'src/mc/world/actor/Mob.h',
    'src/mc/world/actor/Actor.h',
    'src/mc/util/NamedMolangScript.h',
    'src/mc/world/actor/animation/CommonResourceDefinitionMap.h',
    'src/mc/world/actor/AnimationScriptsDescription.h',
    'src/mc/server/commands/CommandOrigin.h',
    'src/mc/server/commands/CommandOutput.h',
    'src/mc/server/commands/CommandOutputParameter.h',
    'src/mc/server/commands/CommandOutputMessage.h'
)
Push-Location $PSScriptRoot
try {
    & ./run-ll-full.ps1 -Output $Output -ExtraFilter $Headers
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
