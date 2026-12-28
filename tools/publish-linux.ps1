<#
.SYNOPSIS
  Publishes the Linux version (the 2D game through our own OpenGL engine) as one .tar.gz for a tester.

.DESCRIPTION
  Works in Windows PowerShell 5.1 (and 7). The version is <GameVersion> (else <Version>) in src\ArcanaDuel.Gl2D\ArcanaDuel.Gl2D.csproj
  (0.8.3.1 makes WizardsDuelGL-0.8.3.1-linux-x64.tar.gz). Inside: the folder WizardsDuelGL-<version> with the program
  WizardsDuelGL (one file, .NET inside, the run bit set) and TRY-THIS.txt, what the tester should try and send back.

  Linux can not be run here, so before packing it runs the same code on Windows with --check (the window opens, paints
  parchment and reads it back). A version that is out is never replaced, except with -Replace.
  A build with -Label is a test build that may live beside the others: WizardsDuelGL-<version>-<label>-linux-x64.tar.gz,
  which never needs -Replace (a second build with the same label overwrites the first).
  Nothing else in the output folder is touched.

.PARAMETER OutputDir
  Where the archive goes. Default: dist\WizardsDuelLinux under the project root.

.PARAMETER Replace
  Publish this version again although it is already out.

.PARAMETER Label
  A short name for a test build (letters, digits, dot, dash, underscore), put into the archive and the folder name:
  -Label duel makes WizardsDuelGL-0.8.3.1-duel-linux-x64.tar.gz. Without it the build is the version itself.

.PARAMETER SkipWindowsCheck
  Do not run the --check on Windows first.

.PARAMETER WhatIf
  Only print the version and the archive that would be made, then exit 0. Builds and writes nothing.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\publish-linux.ps1
#>
[CmdletBinding()]
param(
    [string]$OutputDir,
    [switch]$Replace,
    [string]$Label,
    [switch]$SkipWindowsCheck,
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\ArcanaDuel.Gl2D\ArcanaDuel.Gl2D.csproj'
$notes = Join-Path $root 'tools\linux\TRY-THIS.txt'
$pack = Join-Path $root 'tools\linux\pack.py'
if (-not $OutputDir) { $OutputDir = Join-Path $root 'dist\WizardsDuelLinux' }
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)

if (-not (Test-Path -LiteralPath $project)) { throw "Cannot find the project: $project" }
# The name of the release is <GameVersion> (3 to 5 numbers, 0.8.4.3.1); a project without one uses <Version>.
$projectText = [System.IO.File]::ReadAllText($project)
if ($projectText -match '<GameVersion>(\d+(?:\.\d+){2,4})</GameVersion>') { $version = $Matches[1] }
elseif ($projectText -match '<Version>(\d+(?:\.\d+){2,4})</Version>') { $version = $Matches[1] }
else { throw "No <GameVersion> or <Version> (x.y.z up to x.y.z.w.v) in $project" }
if ($Label -and $Label -notmatch '^[A-Za-z0-9._-]+$') { throw "-Label may only hold letters, digits, dot, dash and underscore: '$Label'" }
$build = if ($Label) { "$version-$Label" } else { $version }
$archiveName = "WizardsDuelGL-$build-linux-x64.tar.gz"
$target = Join-Path $OutputDir $archiveName

# -WhatIf: say the version and the file it would make, then stop before anything is built or written.
if ($WhatIf) {
    Write-Host "WhatIf: version $version"
    Write-Host "WhatIf: target  $target"
    exit 0
}
if ((Test-Path -LiteralPath $target) -and -not $Replace -and -not $Label) {
    throw "Version $version is already out: $target. Raise <Version> in ArcanaDuel.Gl2D.csproj, or use -Replace. Nothing was changed."
}

$stamp = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("WizardsDuelGL-publish-" + $stamp)

try {
    New-Item -ItemType Directory -Path $work -Force | Out-Null

    if (-not $SkipWindowsCheck) {
        Write-Host "Checking the same code on Windows (--check) ..."
        & dotnet run --project $project -c Release -- --check | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "The --check on Windows failed (exit $LASTEXITCODE). Nothing was published." }

        # And one whole seeded duel, headless, on the Windows build of Gl2D. It must exit 0 AND print the pinned
        # deterministic line for seed 21 - the same result the WPF game gives. A different line means the shared rules
        # or content changed and this build would play differently from the others, so it must not go out. Update this
        # one line only on a deliberate, user-approved content change (then both WPF and GL print the new line).
        $expected = 'Duel over after 10 rounds (seed 21): the other side won.'
        Write-Host "Playing one seeded duel on Windows (--autoplay 21) ..."
        $play = & dotnet run --project $project -c Release -- --autoplay 21 2>&1
        $play | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "The --autoplay 21 on Windows failed (exit $LASTEXITCODE). Nothing was published." }
        if ($play -notcontains $expected) { throw "The --autoplay 21 line was wrong (expected: $expected). The shared rules or content changed; nothing was published." }
    }

    $out = Join-Path $work 'out'
    $flags = @(
        'publish', $project,
        '-c', 'Release', '-r', 'linux-x64', '--self-contained', 'true',
        '-o', $out,
        '--artifacts-path', (Join-Path $work 'artifacts'),
        '-p:DebugType=none', '-p:DebugSymbols=false', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishReadyToRun=true',
        '-v', 'minimal', '-nologo'
    )
    Write-Host ("dotnet " + ($flags -join ' '))
    & dotnet @flags | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

    $files = @(Get-ChildItem -LiteralPath $out -Recurse -File)
    if ($files.Count -ne 1 -or $files[0].Name -ne 'WizardsDuelGL') { throw "Expected only WizardsDuelGL in $out, found: $($files.Name -join ', ')" }
    $program = $files[0].FullName

    # A Linux program starts with the four bytes 0x7F 'E' 'L' 'F'.
    $head = [System.IO.File]::ReadAllBytes($program)[0..3]
    if ($head[0] -ne 0x7F -or $head[1] -ne 0x45 -or $head[2] -ne 0x4C -or $head[3] -ne 0x46) { throw "$program is not a Linux program (no ELF header)." }

    $notesOut = Join-Path $work 'TRY-THIS.txt'
    $text = [System.IO.File]::ReadAllText($notes).Replace('{VERSION}', $version).Replace('{FOLDER}', "WizardsDuelGL-$build").Replace('{ARCHIVE}', $archiveName).Replace("`r`n", "`n")
    [System.IO.File]::WriteAllText($notesOut, $text, (New-Object System.Text.UTF8Encoding($false)))

    $archive = Join-Path $work $archiveName
    & python -I $pack $program $notesOut $archive "WizardsDuelGL-$build" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Packing failed (exit $LASTEXITCODE)." }

    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
    Copy-Item -LiteralPath $archive -Destination $target -Force

    Write-Host ""
    Write-Host ("Published Linux version {0}: {1}  ({2} MB)" -f $build, $target, [Math]::Round((Get-Item -LiteralPath $target).Length / 1MB, 1))
    Write-Host "  Not run on Linux: that is the tester's part (TRY-THIS.txt inside)."
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
