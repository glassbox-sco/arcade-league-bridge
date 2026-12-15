[CmdletBinding()]
param(
    [ValidateSet('win-x64')]
    [string]$RuntimeIdentifier = 'win-x64'
)

$ErrorActionPreference = 'Stop'

$InstallerDirectory = $PSScriptRoot
$OriginalProjectRoot = Split-Path -Parent $InstallerDirectory
$OriginalProjectFile = Join-Path $OriginalProjectRoot 'ArcadeLeagueBridge.csproj'
$OriginalInnoScript = Join-Path $InstallerDirectory 'ArcadeLeagueBridge.iss'
$OriginalInstallerOutputDirectory = Join-Path $OriginalProjectRoot 'artifacts\installer'

if (-not (Test-Path -LiteralPath $OriginalProjectFile)) {
    throw "Project file not found: $OriginalProjectFile"
}
if (-not (Test-Path -LiteralPath $OriginalInnoScript)) {
    throw "Inno Setup script not found: $OriginalInnoScript"
}

# Read the version from the project file so it only has to be changed in one place.
[xml]$ProjectXml = Get-Content -LiteralPath $OriginalProjectFile -Raw
$ProjectVersion = @($ProjectXml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ }) | Select-Object -First 1
$VersionMatch = [regex]::Match([string]$ProjectVersion, '^(?<base>\d+\.\d+\.\d+)(?:-preview(?<preview>\d+))?$')
if (-not $VersionMatch.Success) {
    throw "Could not read a version like 0.6.0 or 0.6.0-preview14 from <Version> in $OriginalProjectFile (found '$ProjectVersion')."
}
$VersionBase = $VersionMatch.Groups['base'].Value
if ($VersionMatch.Groups['preview'].Success) {
    $PreviewNumber = [int]$VersionMatch.Groups['preview'].Value
    # Windows file versions have four numbers. Previews use the preview number;
    # the final release uses 1000 so it always counts as newer than any preview.
    $NumericVersion = "$VersionBase.$PreviewNumber"
    $DisplayVersion = "$VersionBase Preview $PreviewNumber"
}
else {
    $NumericVersion = "$VersionBase.1000"
    $DisplayVersion = $VersionBase
}
$InstallerBaseName = "ArcadeLeagueBridge-$ProjectVersion-$RuntimeIdentifier-setup"
Write-Host "Building Arcade League Desktop Companion $DisplayVersion ($ProjectVersion)" -ForegroundColor Cyan

$DotNet = Get-Command 'dotnet' -ErrorAction SilentlyContinue
if ($null -eq $DotNet) {
    throw 'The .NET 10 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 and run this script again.'
}

$SdkList = (& $DotNet.Source --list-sdks 2>&1 | Out-String)
if ($LASTEXITCODE -ne 0 -or $SdkList -notmatch '(?m)^\s*10\.') {
    throw "The .NET 10 SDK was not found. Installed SDKs:`n$SdkList`nInstall the .NET 10 SDK and retry."
}

$InnoCandidates = @()
if ($env:INNO_SETUP_COMPILER) {
    $InnoCandidates += $env:INNO_SETUP_COMPILER
}
$InnoCandidates += @(
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
)
$InnoCommand = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
if ($null -ne $InnoCommand) {
    $InnoCandidates = @($InnoCommand.Source) + $InnoCandidates
}
$InnoCompiler = $InnoCandidates |
    Where-Object { $_ -and (Test-Path -LiteralPath $_) } |
    Select-Object -First 1

if (-not $InnoCompiler) {
    throw 'Inno Setup 6.3 or later (or Inno Setup 7) compiler (ISCC.exe) was not found. Install a supported version from https://jrsoftware.org/isinfo.php, or set INNO_SETUP_COMPILER to the full path of ISCC.exe.'
}

# x64compatible was introduced in Inno Setup 6.3. Do not rely only on the
# executable's Windows VersionInfo: some Inno Setup 7 installations report
# ProductVersion/FileVersion as 0.0.0.0 even though the compiler supports it.
# Instead, compile a tiny temporary script containing the exact architecture
# directives used by ArcadeLeagueBridge.iss. This tests the required feature
# directly and works with Inno Setup 6.3+ and Inno Setup 7.
$InnoVersionInfo = (Get-Item -LiteralPath $InnoCompiler).VersionInfo
$InnoVersionText = $null
foreach ($VersionCandidate in @($InnoVersionInfo.ProductVersion, $InnoVersionInfo.FileVersion)) {
    if ([string]::IsNullOrWhiteSpace([string]$VersionCandidate)) {
        continue
    }

    $VersionMatch = [regex]::Match([string]$VersionCandidate, '(?<major>\d+)\.(?<minor>\d+)')
    if ($VersionMatch.Success) {
        $CandidateMajor = [int]$VersionMatch.Groups['major'].Value
        if ($CandidateMajor -gt 0) {
            $InnoVersionText = [string]$VersionCandidate
            break
        }
    }
}
if (-not $InnoVersionText) {
    $InnoFolderName = Split-Path -Leaf (Split-Path -Parent $InnoCompiler)
    $FolderVersionMatch = [regex]::Match($InnoFolderName, '^Inno Setup\s+(?<major>\d+)(?:\.(?<minor>\d+))?$')
    if ($FolderVersionMatch.Success) {
        $FolderMajor = [int]$FolderVersionMatch.Groups['major'].Value
        if ($FolderMajor -ge 7) {
            $InnoVersionText = "$FolderMajor.x (from installation folder)"
        }
    }
}
if (-not $InnoVersionText) {
    $InnoVersionText = 'version not exposed by executable metadata'
}

$InnoProbeRoot = Join-Path ([System.IO.Path]::GetTempPath()) "ArcadeLeagueBridge-InnoProbe-$([Guid]::NewGuid().ToString('N'))"
$InnoProbeScript = Join-Path $InnoProbeRoot 'ArchitectureCompatibilityProbe.iss'
New-Item -ItemType Directory -Path $InnoProbeRoot -Force | Out-Null
try {
    @'
[Setup]
AppId=ArcadeLeagueBridgeInnoCompatibilityProbe
AppName=Arcade League Bridge Inno Compatibility Probe
AppVersion=1.0.0
DefaultDirName={autopf}\ArcadeLeagueBridgeInnoCompatibilityProbe
PrivilegesRequired=lowest
Uninstallable=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=InnoCompatibilityProbe
'@ | Set-Content -LiteralPath $InnoProbeScript -Encoding UTF8

    Push-Location $InnoProbeRoot
    try {
        $InnoProbeOutput = (& $InnoCompiler $InnoProbeScript 2>&1 | Out-String)
        $InnoProbeExitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }

    if ($InnoProbeExitCode -ne 0) {
        throw "The selected Inno Setup compiler does not appear to support the x64compatible architecture directives required by this installer. Required: Inno Setup 6.3 or later, or Inno Setup 7. Compiler: $InnoCompiler`nCompiler output:`n$InnoProbeOutput"
    }
}
finally {
    if (Test-Path -LiteralPath $InnoProbeRoot) {
        Remove-Item -LiteralPath $InnoProbeRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Write-Host "Using Inno Setup $InnoVersionText at $InnoCompiler (x64compatible support confirmed)" -ForegroundColor Green

# NETSDK1004 can occur when the project path contains a literal percent sign.
# The user's log showed %20 in the script path. Build from a fresh temporary
# copy whose path is guaranteed not to contain percent characters. This also
# ensures no stale bin/obj/artifacts directories can affect restore or publish.
$TempBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
if ($TempBase.Contains('%')) {
    $TempBase = Join-Path $env:LOCALAPPDATA 'Temp'
}
if ($TempBase.Contains('%')) {
    throw "The temporary directory contains a percent character, which can trigger NETSDK1004: $TempBase"
}

$BuildId = [Guid]::NewGuid().ToString('N')
$StageRoot = Join-Path $TempBase "ArcadeLeagueBridge-Build-$BuildId"
$StageInstallerDirectory = Join-Path $StageRoot 'Installer'
$StageProjectFile = Join-Path $StageRoot 'ArcadeLeagueBridge.csproj'
$StageInnoScript = Join-Path $StageInstallerDirectory 'ArcadeLeagueBridge.iss'
$StageObjDirectory = Join-Path $StageRoot 'obj'
$StagePublishDirectory = Join-Path $StageRoot "artifacts\publish\$RuntimeIdentifier"
$StageInstallerOutputDirectory = Join-Path $StageRoot 'artifacts\installer'
$AssetsFile = Join-Path $StageObjDirectory 'project.assets.json'

Write-Host 'Preparing a clean build copy...' -ForegroundColor Cyan
Write-Host "Original source: $OriginalProjectRoot"
Write-Host "Temporary build: $StageRoot"
New-Item -ItemType Directory -Path $StageRoot -Force | Out-Null

try {
    Get-ChildItem -LiteralPath $OriginalProjectRoot -Force |
        Where-Object { $_.Name -notin @('bin', 'obj', 'artifacts', '.git') } |
        ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination $StageRoot -Recurse -Force
        }

    if (-not (Test-Path -LiteralPath $StageProjectFile)) {
        throw "Staged project file not found: $StageProjectFile"
    }
    if (-not (Test-Path -LiteralPath $StageInnoScript)) {
        throw "Staged Inno Setup script not found: $StageInnoScript"
    }

    New-Item -ItemType Directory -Path $StageObjDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $StagePublishDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $StageInstallerOutputDirectory -Force | Out-Null

    # Set both intermediate-path properties explicitly and identically for
    # restore and publish. MSBuildProjectExtensionsPath is where NuGet writes
    # project.assets.json; BaseIntermediateOutputPath keeps all obj output in
    # the same known folder.
    $IntermediatePath = $StageObjDirectory.TrimEnd('\') + '\'
    $IntermediateProperties = @(
        "-p:BaseIntermediateOutputPath=$IntermediatePath",
        "-p:MSBuildProjectExtensionsPath=$IntermediatePath"
    )

    Write-Host "Restoring NuGet packages for $RuntimeIdentifier..." -ForegroundColor Cyan
    $RestoreArguments = @(
        'restore', $StageProjectFile,
        '--runtime', $RuntimeIdentifier,
        '--force',
        '--verbosity', 'normal'
    ) + $IntermediateProperties

    & $DotNet.Source @RestoreArguments
    $RestoreExitCode = $LASTEXITCODE
    if ($RestoreExitCode -ne 0) {
        throw "dotnet restore failed with exit code $RestoreExitCode. No installer was created. Build copy retained at: $StageRoot"
    }

    if (-not (Test-Path -LiteralPath $AssetsFile)) {
        $FoundAssets = @(Get-ChildItem -LiteralPath $StageRoot -Filter 'project.assets.json' -File -Recurse -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName)
        $FoundText = if ($FoundAssets.Count -gt 0) { $FoundAssets -join "`n" } else { '(none found)' }
        throw "NuGet restore returned success but did not create the expected assets file:`n$AssetsFile`nAssets files found elsewhere:`n$FoundText`nBuild copy retained at: $StageRoot"
    }
    Write-Host "Verified NuGet assets: $AssetsFile" -ForegroundColor Green

    Write-Host "Publishing Arcade League Bridge for $RuntimeIdentifier..." -ForegroundColor Cyan
    $PublishArguments = @(
        'publish', $StageProjectFile,
        '--configuration', 'Release',
        '--runtime', $RuntimeIdentifier,
        '--self-contained', 'true',
        '--no-restore',
        '-p:PublishSingleFile=false',
        '-p:DebugType=None',
        '-p:DebugSymbols=false',
        '--verbosity', 'minimal',
        '--output', $StagePublishDirectory
    ) + $IntermediateProperties

    & $DotNet.Source @PublishArguments
    $PublishExitCode = $LASTEXITCODE
    if ($PublishExitCode -ne 0) {
        throw "dotnet publish failed with exit code $PublishExitCode. No installer was created. Build copy retained at: $StageRoot"
    }

    $ApplicationExe = Join-Path $StagePublishDirectory 'ArcadeLeagueBridge.exe'
    if (-not (Test-Path -LiteralPath $ApplicationExe)) {
        throw "Publish completed but ArcadeLeagueBridge.exe was not found in $StagePublishDirectory. Build copy retained at: $StageRoot"
    }

    Write-Host 'Compiling the Windows installer...' -ForegroundColor Cyan
    Push-Location $StageInstallerDirectory
    try {
        & $InnoCompiler "/DMyAppVersion=$NumericVersion" "/DMyAppDisplayVersion=$DisplayVersion" "/DMyOutputBaseFilename=$InstallerBaseName" $StageInnoScript
        if ($LASTEXITCODE -ne 0) {
            throw "Inno Setup compilation failed with exit code $LASTEXITCODE. Build copy retained at: $StageRoot"
        }
    }
    finally {
        Pop-Location
    }

    $StageInstallerExe = Join-Path $StageInstallerOutputDirectory "$InstallerBaseName.exe"
    if (-not (Test-Path -LiteralPath $StageInstallerExe)) {
        throw "Inno Setup reported success but the installer was not found: $StageInstallerExe"
    }

    New-Item -ItemType Directory -Path $OriginalInstallerOutputDirectory -Force | Out-Null
    $FinalInstallerExe = Join-Path $OriginalInstallerOutputDirectory "$InstallerBaseName.exe"
    Copy-Item -LiteralPath $StageInstallerExe -Destination $FinalInstallerExe -Force

    Write-Host ''
    Write-Host 'Installer created successfully:' -ForegroundColor Green
    Write-Host $FinalInstallerExe -ForegroundColor Green
    Write-Host "Clean build files retained at: $StageRoot"
}
catch {
    Write-Host ''
    Write-Host $_.Exception.Message -ForegroundColor Red
    throw
}
