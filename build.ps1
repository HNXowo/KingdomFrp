# 使用游戏目录内的互操作程序集编译插件。
param([string]$GameDir = (Split-Path $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$interop = Join-Path $GameDir 'BepInEx/interop'
if (!(Test-Path "$interop/Assembly-CSharp.dll")) { throw 'Start the game with the IL2CPP loader once before building.' }
$sdk = @(dotnet --list-sdks)[-1]
if ($sdk -notmatch '^([^ ]+) \[(.*)\]$') { throw 'Install the .NET SDK to rebuild the mod.' }
$compiler = Join-Path (Join-Path $Matches[2] $Matches[1]) 'Roslyn/bincore/csc.dll'
$refs = foreach ($folder in @("$GameDir/dotnet", "$GameDir/BepInEx/core", $interop)) {
    foreach ($file in Get-ChildItem -LiteralPath $folder -Filter '*.dll') {
        try { [void][Reflection.AssemblyName]::GetAssemblyName($file.FullName) } catch { continue }
        "/r:$($file.FullName)"
    }
}
$outDir = Join-Path $GameDir 'BepInEx/plugins/KingdomFrp'
[void](New-Item $outDir -ItemType Directory -Force)
dotnet $compiler /nologo /nostdlib+ /target:library /optimize+ "/out:$outDir/KingdomFrp.dll" @refs "$PSScriptRoot/Plugin.cs" "$PSScriptRoot/RoomPanel.cs" "$PSScriptRoot/Endpoint.cs" "$PSScriptRoot/SessionState.cs"
if ($LASTEXITCODE) { throw 'Compilation failed.' }


