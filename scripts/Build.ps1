[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [Parameter(Mandatory = $true)][string]$FrostyDirectory,
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'build')
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$frosty = (Resolve-Path -LiteralPath $FrostyDirectory).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$builder = Join-Path $frosty 'NativeMinimapBuilder.exe'

# Frosty resolves profiles and plugins beside the executable, not beside the source.
$compilerArgs = @('/nologo', '/target:exe', '/platform:x64', "/out:$builder")
foreach ($assembly in @('FrostySdk.dll', 'FrostyHash.dll', 'FrostyCore.dll', 'Newtonsoft.Json.dll')) {
    $compilerArgs += "/r:$(Join-Path $frosty $assembly)"
}
$compilerArgs += '/r:Microsoft.CSharp.dll'
$compilerArgs += (Join-Path $repo 'src\BuildMap.cs')
$compilerArgs += (Join-Path $repo 'src\HashFix.cs')

& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed' }
& $builder $game $output
if ($LASTEXITCODE -ne 0) { throw 'Mod packaging failed' }
Write-Output "Package generated: $(Join-Path $output 'PersistentMap.fbmod')"
Write-Output 'No game launch or mod installation was performed.'
