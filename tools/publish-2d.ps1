<#
.SYNOPSIS
  Publishes the 2D version: one exe for every version (0.8.1, 0.8.2 ...), with everything inside.

.DESCRIPTION
  Works in Windows PowerShell 5.1 (and 7). The version is <GameVersion> (else <Version>) in ArcanaDuel.App.csproj. Version 0.8.1 becomes WizardsDuel-0.8.1.exe.
  Every version keeps a file of its own, so a player can go back to an older one (user, 2026-12-04, until there is a launcher). A version that is out is
  never replaced, except with -Replace. WizardsDuel-0.7.exe and WizardsDuel-0.8.exe are from before: they hold 0.7.10 and the first build of 0.8.1.

  Everybody in a duel needs the same file: a second build of the same code already counts as another version.

  It publishes into a staging folder first and checks that the program starts and plays one whole duel (--autoplay 7 must exit 0).
  Nothing in the output folder is ever deleted: the user keeps own files there.

.PARAMETER OutputDir
  Where the program goes. Default: dist\WizardsDuel under the project root.

.PARAMETER Replace
  Publish this version again although it is already out. Everybody who plays together then needs the new file.

.PARAMETER SkipSmokeTest
  Do not start the published program to check it.

.PARAMETER OpenGL
  Publish the OpenGL version (ArcanaDuel.Gl2D, career mode in 3D) as the Windows game instead of the WPF one.

.PARAMETER WhatIf
  Only print the version and the file name that would be made, then exit 0. Builds and writes nothing.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\publish-2d.ps1
  powershell -ExecutionPolicy Bypass -File tools\publish-2d.ps1 -OutputDir C:\Temp\WizardsDuelTest
#>
[CmdletBinding()]
param(
    [string]$OutputDir,
    [switch]$Replace,
    [switch]$SkipSmokeTest,
    [switch]$OpenGL,
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\ArcanaDuel.App\ArcanaDuel.App.csproj'
$program = 'WizardsDuel.exe'
if ($OpenGL) { $project = Join-Path $root 'src\ArcanaDuel.Gl2D\ArcanaDuel.Gl2D.csproj'; $program = 'WizardsDuelGL.exe' }
if (-not $OutputDir) { $OutputDir = Join-Path $root 'dist\WizardsDuel' }
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)

if (-not (Test-Path -LiteralPath $project)) { throw "Cannot find the app project: $project" }
# The name of the release is <GameVersion> (3 to 5 numbers, 0.8.4.3.1); a project without one uses <Version>.
$projectText = [System.IO.File]::ReadAllText($project)
if ($projectText -match '<GameVersion>(\d+(?:\.\d+){2,4})</GameVersion>') { $version = $Matches[1] }
elseif ($projectText -match '<Version>(\d+(?:\.\d+){2,4})</Version>') { $version = $Matches[1] }
else { throw "No <GameVersion> or <Version> (x.y.z up to x.y.z.w.v) in $project" }
$target = Join-Path $OutputDir "WizardsDuel-$version.exe"

# -WhatIf: say the version and the file it would make, then stop before anything is built or written.
if ($WhatIf) {
    Write-Host "WhatIf: version $version"
    Write-Host "WhatIf: target  $target"
    exit 0
}

# A version that is out stays as it is, and a running game cannot be replaced. Say so before building.
if (Test-Path -LiteralPath $target) {
    if (-not $Replace) { throw "Version $version is already out: $target. Raise <Version> in ArcanaDuel.App.csproj, or use -Replace. Nothing was changed." }
    try { [System.IO.File]::Open($target, 'Open', 'ReadWrite', 'None').Dispose() }
    catch { throw "Cannot replace $target. Is the game still open? Nothing was changed." }
}

$stamp = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("WizardsDuel-publish-" + $stamp)

function Invoke-Publish {
    $out = Join-Path $work 'out'
    $flags = @(
        'publish', $project,
        '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-o', $out,
        '--artifacts-path', (Join-Path $work 'artifacts'),
        '-p:DebugType=none', '-p:DebugSymbols=false', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishReadyToRun=true',
        '-v', 'minimal', '-nologo'
    )
    Write-Host ("dotnet " + ($flags -join ' '))
    & dotnet @flags | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }
    $files = @(Get-ChildItem -LiteralPath $out -Recurse -File)
    if ($files.Count -ne 1 -or $files[0].Name -ne $program) { throw "Expected only $program in $out, found: $($files.Name -join ', ')" }
    return $files[0].FullName
}

# Starts the exe with --autoplay 7 (one whole duel, no window) and returns the exit code; -1 on a timeout.
function Test-Starts([string]$exe) {
    $p = Start-Process -FilePath $exe -ArgumentList '--autoplay', '7' -PassThru -WindowStyle Hidden
    $null = $p.Handle
    if (-not $p.WaitForExit(120000)) {
        try { $p.Kill() } catch { }
        return -1
    }
    return $p.ExitCode
}

try {
    New-Item -ItemType Directory -Path $work -Force | Out-Null

    $exe = Invoke-Publish
    if (-not $SkipSmokeTest) {
        $code = Test-Starts $exe
        if ($code -ne 0) { throw "The program did not start cleanly (--autoplay 7 exit $code). Nothing was published." }
    }

    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
    Copy-Item -LiteralPath $exe -Destination $target -Force

    Write-Host ""
    Write-Host ("Published version {0}: {1}  ({2} MB)" -f $version, $target, [Math]::Round((Get-Item -LiteralPath $target).Length / 1MB, 1))
    if ($SkipSmokeTest) { Write-Host "  Not started (smoke test skipped)." } else { Write-Host "  Started and played one duel: exit 0." }
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
