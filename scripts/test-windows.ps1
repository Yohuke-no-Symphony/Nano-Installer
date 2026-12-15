#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Cli,
    [string] $Templates,
    [ValidateSet('CurrentUser', 'AllUsers')][string] $Scope = 'CurrentUser',
    [string] $MakeNsis,
    [switch] $RequireLegacy
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or ![Environment]::Is64BitProcess)
{
    throw 'Run this script in 64-bit Windows PowerShell or pwsh.'
}
$allUsers = $Scope -eq 'AllUsers'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try
{
    $admin = [Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}
finally
{
    $identity.Dispose()
}
if ($allUsers -ne $admin)
{
    throw 'Run CurrentUser without elevation and AllUsers from an administrative shell.'
}
if (!$MakeNsis)
{
    $compiler = Get-Command makensis.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($compiler)
    {
        $MakeNsis = $compiler.Source
    }
}
if ($RequireLegacy -and !$MakeNsis)
{
    throw 'Legacy migration coverage was requested. Supply -MakeNsis or put makensis.exe on PATH.'
}

function Invoke-TestProcess
{
    param([string] $Binary, [string] $Arguments, [switch] $ExpectFailure)
    $process = Start-Process -FilePath $Binary -ArgumentList $Arguments -PassThru
    try
    {
        if (!$process.WaitForExit(180000))
        {
            throw "Timed out waiting for $Binary"
        }
        if (($process.ExitCode -eq 0) -eq $ExpectFailure.IsPresent)
        {
            throw "Unexpected exit code $($process.ExitCode) from $Binary $Arguments"
        }
    }
    finally
    {
        $process.Dispose()
    }
}

function New-TestPackage
{
    param([int] $Build, [string] $Cli, [string] $Templates)
    $source = Join-Path $workspace 'fixture.nsiw'
    $project = @'
[Setup]
Id=__ID__
Name=__ID__
Version=1.0.0
FileVersion=1.0.0.__BUILD__
EntryPoint=App.exe
LaunchApplication=false

[Files.App]
Source=payload
Include=**/*
Required=App.exe

[Prerequisites.Check]
Source=check.exe
Arguments=/d /c exit 7
DetectHive=__HIVE__
DetectKey=Software\NanoInstallerTests\__ID__-Runtime
DetectValue=Version
MinVersion=1.1

[Environment.Home]
Type=SetVariable
Name=__VARIABLE___HOME
Value={app}\v__BUILD__

[Environment.External]
Type=SetVariable
Name=__VARIABLE___EXTERNAL
Value=build-__BUILD__

[Upgrade]
Legacy=NSIS
RegistryId=__ID__

[Uninstall]
CleanupText=Also remove my test data

[UninstallActions.Profile]
Type=RemoveDirectory
Root=ProductAppData
Target=.
Condition=Uninstall.Cleanup

[Shortcuts.Menu]
Location=StartMenu
Name=__ID__/App
Target=App.exe
Icon=App.exe
IconIndex=0
WorkingDirectory=work

[Directories.Work]
Path=work

[FileAssociations.Project]
Extension=.__ID__
Name=Test project __BUILD__
Target=App.exe
Icon=App.exe
IconIndex=0

[UrlProtocols.ProjectLink]
Scheme=__ID__-link
Name=Test link __BUILD__
Target=Viewer.exe

[Shortcuts.Desktop]
Location=Desktop
Name=__ID__
Target=App.exe

[Registry.Marker]
Key=Software\NanoInstallerTests\__ID__
Name=Root
Value={app}
'@
    $project = $project.Replace('__VARIABLE__', $variable).Replace('__HIVE__', $hive)
    [IO.File]::WriteAllText($source, $project.Replace('__ID__', $id).Replace('__BUILD__', [string]$Build))
    $arguments = @('build', $source, '--output', (Join-Path $workspace "build-$Build"), '--json')
    if ($Templates)
    {
        $arguments += @('--templates', $Templates)
    }
    $output = & $Cli @arguments
    if ($LASTEXITCODE -ne 0)
    {
        throw 'CLI failed to build the isolated test package.'
    }
    $result = $output | ConvertFrom-Json
    $null = & $Cli verify $result.path --json
    if ($LASTEXITCODE -ne 0)
    {
        throw 'Built package failed verification.'
    }
    return $result.path
}

function Get-TestRegistryValue
{
    param([string] $Path, [string] $Name = '')
    $key = Get-Item -LiteralPath $Path
    try { return $key.GetValue($Name) }
    finally { $key.Dispose() }
}

function Assert-TestShellIntegration
{
    param([int] $Build)
    $binary = Join-Path $destination 'App.exe'
    $viewer = Join-Path $destination 'Viewer.exe'
    if ((Get-TestRegistryValue $protocol) -cne "URL:Test link $Build" -or
        (Get-TestRegistryValue $protocol 'URL Protocol') -cne '' -or
        (Get-TestRegistryValue "$protocol\shell\open\command") -cne ('"' + $viewer + '" "%1"') -or
        (Get-TestRegistryValue "$protocol\DefaultIcon") -cne ('"' + $viewer + '",0'))
    {
        throw 'URL protocol registration does not match the project.'
    }
    if ((Get-TestRegistryValue $handler) -cne "Test project $Build" -or
        (Get-TestRegistryValue "$handler\shell\open\command") -cne ('"' + $binary + '" "%1"') -or
        (Get-TestRegistryValue "$handler\DefaultIcon") -cne ('"' + $binary + '",0') -or
        (Get-TestRegistryValue $extension) -cne 'ExistingViewer' -or
        (Get-TestRegistryValue "$extension\OpenWithProgids" "$id.Project") -cne '')
    {
        throw 'The file association is missing or changed the existing default viewer.'
    }
    $shell = New-Object -ComObject WScript.Shell
    try
    {
        $shortcut = $shell.CreateShortcut((Join-Path $menu 'App.lnk'))
        try
        {
            $icon = $shortcut.IconLocation -split ',\s*(?=\d+$)'
            if ($shortcut.WorkingDirectory -ne (Join-Path $destination 'work') -or
                $icon.Count -ne 2 -or $icon[0].Trim('"') -ne $binary -or $icon[1] -ne '0')
            {
                throw 'Shortcut working directory or icon does not match the project.'
            }
        }
        finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut) }
    }
    finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) }
}

function Set-TestUserLink
{
    param([string] $Path)
    Remove-Item -LiteralPath $Path
    $shell = New-Object -ComObject WScript.Shell
    try
    {
        $shortcut = $shell.CreateShortcut($Path)
        try
        {
            $shortcut.TargetPath = Join-Path ([Environment]::SystemDirectory) 'notepad.exe'
            $shortcut.Description = 'Existing personal shortcut'
            $shortcut.Save()
        }
        finally
        {
            $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut)
        }
    }
    finally
    {
        $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Install-LegacyFixture
{
    $source = Join-Path $workspace 'legacy.nsi'
    $legacy = @'
Unicode true
Name "__ID__"
OutFile "legacy.exe"
RequestExecutionLevel user
SilentInstall silent
SilentUnInstall silent
Section
  SetRegView 64
  SetOutPath "$INSTDIR"
  File "payload\App.exe"
  File "obsolete.txt"
  WriteINIStr "$INSTDIR\install-state.ini" "Install" "Mode" "__SCOPE__"
  WriteINIStr "$INSTDIR\install-state.ini" "Install" "Language" "1033"
  WriteINIStr "$INSTDIR\install-state.ini" "Install" "DesktopShortcut" "1"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  SetShellVarContext __CONTEXT__
  CreateShortCut "$DESKTOP\__ID__.lnk" "$INSTDIR\App.exe"
  WriteRegStr __HIVE__ "__KEY__" "InstallLocation" "$INSTDIR"
  WriteRegStr __HIVE__ "__KEY__" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\" /__SCOPE__'
SectionEnd
Section "Uninstall"
  SetRegView 64
  SetShellVarContext __CONTEXT__
  Delete "$DESKTOP\__ID__.lnk"
  Delete "$INSTDIR\App.exe"
  Delete "$INSTDIR\obsolete.txt"
  Delete "$INSTDIR\install-state.ini"
  DeleteRegKey __HIVE__ "__KEY__"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
'@
    $context = if ($allUsers) { 'all' } else { 'current' }
    [IO.File]::WriteAllText($source, $legacy.Replace('__CONTEXT__', $context).Replace('__ID__', $id).Replace('__KEY__', $uninstallKey).Replace('__SCOPE__', $Scope).Replace('__HIVE__', $hive))
    [IO.File]::WriteAllText((Join-Path $workspace 'obsolete.txt'), 'legacy')
    & $MakeNsis /V2 $source
    if ($LASTEXITCODE -ne 0)
    {
        throw 'Failed to build isolated NSIS fixture.'
    }
    Invoke-TestProcess (Join-Path $workspace 'legacy.exe') "/S /D=$destination"
    [IO.File]::WriteAllText((Join-Path $destination 'personal.txt'), 'mine')
}

function Invoke-TestUpgrade
{
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $destination 'App.exe'), '/d /q /k')
    $start.RedirectStandardInput = $true
    $start.CreateNoWindow = $true
    $start.UseShellExecute = $false
    $caller = [Diagnostics.Process]::Start($start)
    $nonce = [guid]::NewGuid().ToString('N')
    $signal = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::ManualReset, "Local\NanoInstaller.Ready.$nonce")
    $setup = $null
    try
    {
        $setup = Start-Process -FilePath $second -ArgumentList "/S --upgrade --wait-pid $($caller.Id) --ready-event $nonce" -PassThru
        if (!$signal.WaitOne(90000))
        {
            throw 'Upgrade handshake failed.'
        }
        $caller.StandardInput.WriteLine('exit')
        if (!$caller.WaitForExit(5000) -or !$setup.WaitForExit(180000) -or $setup.ExitCode -ne 0)
        {
            throw 'Upgrade failed after the application exited.'
        }
    }
    finally
    {
        if (!$caller.HasExited)
        {
            $caller.StandardInput.Close()
            $null = $caller.WaitForExit(5000)
        }
        $caller.Dispose()
        $signal.Dispose()
        if ($setup)
        {
            $null = $setup.WaitForExit(125000)
            $setup.Dispose()
        }
    }
}

$id = 'NanoTest-' + [guid]::NewGuid().ToString('N')
$workspace = Join-Path ([IO.Path]::GetTempPath()) "Nano Tests $id"
$payload = Join-Path $workspace 'payload'
$parent = if ($allUsers) { $env:ProgramFiles } else { $env:LOCALAPPDATA }
$destination = Join-Path $parent "$id $([char]0x5B89)$([char]0x88C5)"
$hive = if ($allUsers) { 'HKLM' } else { 'HKCU' }
$uninstallKey = "Software\Microsoft\Windows\CurrentVersion\Uninstall\$id"
$registration = "${hive}:\$uninstallKey"
$handler = "${hive}:\Software\Classes\$id.Project"
$extension = "${hive}:\Software\Classes\.$id"
$protocol = "${hive}:\Software\Classes\$id-link"
$custom = "${hive}:\Software\NanoInstallerTests\$id"
$pending = "${hive}:\Software\NanoInstaller"
$customParent = "${hive}:\Software\NanoInstallerTests"
$customParentExists = Test-Path -LiteralPath $customParent
$runtime = "$custom-Runtime"
$environmentKey = if ($allUsers) { 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment' } else { 'HKCU:\Environment' }
$variable = $id.Replace('-', '_')
$environmentTarget = if ($allUsers) { 'Machine' } else { 'User' }
$homeVariable = $variable + '_HOME'
$externalVariable = $variable + '_EXTERNAL'
foreach ($name in @($homeVariable, $externalVariable))
{
    if ($null -ne [Environment]::GetEnvironmentVariable($name, $environmentTarget))
    {
        throw "Test variable is already in use: $name"
    }
}
$unsafe = Join-Path $env:LOCALAPPDATA "$id-unsafe"
$desktopFolder = if ($allUsers) { 'CommonDesktopDirectory' } else { 'DesktopDirectory' }
$programs = if ($allUsers) { 'CommonPrograms' } else { 'Programs' }
$desktop = Join-Path ([Environment]::GetFolderPath($desktopFolder)) "$id.lnk"
$menu = Join-Path ([Environment]::GetFolderPath($programs)) $id
$uninstaller = Join-Path $destination 'Uninstall.exe'
$obsolete = Join-Path $payload 'obsolete.txt'
$personal = Join-Path $destination 'personal.txt'
$version = Join-Path $destination 'version.txt'
$receipt = Join-Path $destination '.nano-install.json'
$profileRoot = Join-Path ([Environment]::GetFolderPath('ApplicationData')) $id
$profileFile = Join-Path $profileRoot 'preferences.json'
foreach ($path in @($workspace, $destination, $unsafe, $desktop, $menu, $registration, $custom, $profileRoot, $handler, $extension, $protocol, $runtime))
{
    if (Test-Path -LiteralPath $path)
    {
        throw "Unexpected test fixture collision at $path"
    }
}

try
{
    $null = [IO.Directory]::CreateDirectory($payload)
    $null = [IO.Directory]::CreateDirectory($profileRoot)
    [IO.File]::WriteAllText($profileFile, 'preserve')
    Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'cmd.exe') -Destination (Join-Path $payload 'App.exe')
    Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'notepad.exe') -Destination (Join-Path $payload 'Viewer.exe')
    Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'cmd.exe') -Destination (Join-Path $workspace 'check.exe')
    [IO.File]::WriteAllText($obsolete, 'v1')
    [IO.File]::WriteAllText((Join-Path $payload 'version.txt'), 'one')
    $first = New-TestPackage -Build 1 -Cli $Cli -Templates $Templates
    Remove-Item -LiteralPath $obsolete
    [IO.File]::WriteAllText((Join-Path $payload 'version.txt'), 'two')
    $second = New-TestPackage -Build 2 -Cli $Cli -Templates $Templates

    $null = New-Item -Path $runtime -Force
    $null = New-ItemProperty -LiteralPath $runtime -Name Version -Value '1.0' -PropertyType String
    Invoke-TestProcess $first "/S /$Scope /D=$destination" -ExpectFailure
    if ((Test-Path -LiteralPath $receipt) -or (Test-Path -LiteralPath $registration) -or (Test-Path -LiteralPath $version) -or
        $null -ne [Environment]::GetEnvironmentVariable($homeVariable, $environmentTarget))
    {
        throw 'A failed prerequisite left product changes.'
    }
    Set-ItemProperty -LiteralPath $runtime -Name Version -Value '1.1'
    $null = New-Item -Path $extension -Value 'ExistingViewer'
    $null = New-Item -Path $handler -Value 'Personal application'
    Invoke-TestProcess $first "/S /$Scope /D=$destination" -ExpectFailure
    if ((Get-TestRegistryValue $handler) -cne 'Personal application' -or (Test-Path -LiteralPath $registration))
    {
        throw 'An existing ProgID was claimed by a new installation.'
    }
    Remove-Item -LiteralPath $handler
    $null = New-Item -Path $protocol -Value 'Existing handler'
    Invoke-TestProcess $first "/S /$Scope /D=$destination" -ExpectFailure
    if ((Get-TestRegistryValue $protocol) -cne 'Existing handler' -or (Test-Path -LiteralPath $registration))
    {
        throw 'A custom URI registration was taken over.'
    }
    Remove-Item -LiteralPath $protocol

    if ($allUsers)
    {
        $null = [IO.Directory]::CreateDirectory($unsafe)
        Invoke-TestProcess $first "/S /AllUsers /D=$unsafe" -ExpectFailure
        if (Test-Path -LiteralPath $registration)
        {
            throw 'The installer accepted an unprotected all-users directory.'
        }
    }
    $modes = @($false)
    if ($MakeNsis)
    {
        $modes += $true
    }
    else
    {
        Write-Warning 'NSIS migration skipped because makensis was not found.'
    }
    foreach ($migrate in $modes)
    {
        [Environment]::SetEnvironmentVariable($homeVariable, 'previous', $environmentTarget)
        Invoke-TestProcess $first "/S /$Scope /OnConflict=Fail /D=$destination" -ExpectFailure
        if ((Test-Path -LiteralPath $receipt) -or [Environment]::GetEnvironmentVariable($homeVariable, $environmentTarget) -cne 'previous')
        {
            throw 'The fail-on-conflict policy replaced an existing value.'
        }
        if ($migrate)
        {
            Install-LegacyFixture
            $original = [IO.File]::ReadAllBytes($desktop)
            $customHash = Set-TestUserLink $desktop
            Invoke-TestProcess $first "/S /$Scope" -ExpectFailure
            if ((Get-FileHash -LiteralPath $desktop).Hash -ne $customHash -or
                !(Test-Path -LiteralPath (Join-Path $destination 'install-state.ini')))
            {
                throw 'Migration destroyed a replaced NSIS desktop shortcut.'
            }
            [IO.File]::WriteAllBytes($desktop, $original)
            Invoke-TestProcess $first "/S /$Scope /OnConflict=Overwrite"
            if ((Test-Path -LiteralPath (Join-Path $destination 'install-state.ini')) -or [IO.File]::ReadAllText($personal) -ne 'mine')
            {
                throw 'Legacy installation state or personal file mismatch.'
            }
        }
        else
        {
            Invoke-TestProcess $first "/S /$Scope /DesktopShortcut /OnConflict=Overwrite /D=$destination"
            [IO.File]::WriteAllText($personal, 'mine')
        }
        if (!(Test-Path -LiteralPath $desktop) -or !(Test-Path -LiteralPath (Join-Path $menu 'App.lnk')) -or
            !(Test-Path -LiteralPath $receipt) -or (Get-ItemProperty -LiteralPath $registration).InstallLocation -ne $destination -or
            (Get-ItemProperty -LiteralPath $custom).Root -ne $destination)
        {
            throw 'Missing registration, ownership record or shortcut.'
        }
        Assert-TestShellIntegration 1
        if ([Environment]::GetEnvironmentVariable($homeVariable, $environmentTarget) -cne "$destination\v1" -or
            [Environment]::GetEnvironmentVariable($externalVariable, $environmentTarget) -cne 'build-1')
        {
            throw 'Named variables were not installed in the selected scope.'
        }
        [Environment]::SetEnvironmentVariable($externalVariable, 'edited', $environmentTarget)
        Set-Item -LiteralPath $handler -Value 'Personal name'
        Invoke-TestProcess $second "/S /$Scope" -ExpectFailure
        if ((Get-TestRegistryValue $handler) -cne 'Personal name' -or [IO.File]::ReadAllText($version) -ne 'one')
        {
            throw 'Upgrade overwrote a modified file handler.'
        }
        Set-Item -LiteralPath $handler -Value 'Test project 1'
        $stream = [IO.File]::Open($version, 'Open', 'Read', 'None')
        try
        {
            Invoke-TestProcess $second "/S /$Scope" -ExpectFailure
        }
        finally
        {
            $stream.Dispose()
        }
        if ([IO.File]::ReadAllText($version) -ne 'one')
        {
            throw 'Locked install was partially replaced.'
        }
        Invoke-TestProcess $second "/S --upgrade --wait-pid $PID" -ExpectFailure
        $personalLinkHash = Set-TestUserLink $desktop
        Invoke-TestUpgrade
        Assert-TestShellIntegration 2
        if ([Environment]::GetEnvironmentVariable($homeVariable, $environmentTarget) -cne "$destination\v2" -or
            [Environment]::GetEnvironmentVariable($externalVariable, $environmentTarget) -cne 'edited')
        {
            throw 'Upgrade failed to distinguish owned and user-edited values.'
        }
        if ((Get-FileHash -LiteralPath $desktop).Hash -ne $personalLinkHash)
        {
            throw 'Upgrade overwrote a replaced personal shortcut.'
        }
        Invoke-TestProcess $first "/S /$Scope" -ExpectFailure
        if ([IO.File]::ReadAllText($version) -ne 'two' -or (Test-Path -LiteralPath (Join-Path $destination 'obsolete.txt')) -or
            [IO.File]::ReadAllText($personal) -ne 'mine' -or !(Test-Path -LiteralPath $desktop))
        {
            throw 'Upgrade did not preserve the right files and preferences.'
        }
        $inventory = [IO.File]::ReadAllText($receipt)
        $record = $inventory | ConvertFrom-Json
        if ($record.UninstallActions.Count -ne 1 -or $record.UninstallActions[0].Values.Root -ne 'ProductAppData' -or
            $record.CleanupText.CleanupText -ne 'Also remove my test data' -or [IO.File]::ReadAllText($profileFile) -ne 'preserve')
        {
            throw 'Upgrade lost the uninstall declaration or modified user data.'
        }
        try
        {
            [IO.File]::WriteAllText($receipt, $inventory.Replace('Also remove my test data', 'Changed cleanup label'))
            Invoke-TestProcess $uninstaller "/S /$Scope _?=$destination" -ExpectFailure
            if (!(Test-Path -LiteralPath $registration) -or !(Test-Path -LiteralPath $version) -or
                [IO.File]::ReadAllText($profileFile) -ne 'preserve')
            {
                throw 'Uninstall changed data after a receipt mismatch.'
            }
        }
        finally
        {
            [IO.File]::WriteAllText($receipt, $inventory)
        }
        Invoke-TestProcess $uninstaller "/S /$Scope _?=$destination"
        if ([Environment]::GetEnvironmentVariable($homeVariable, $environmentTarget) -cne 'previous' -or
            [Environment]::GetEnvironmentVariable($externalVariable, $environmentTarget) -cne 'edited' -or
            (Get-TestRegistryValue $runtime 'Version') -cne '1.1')
        {
            throw 'Uninstall failed to preserve original values, user changes or shared dependencies.'
        }
        Remove-ItemProperty -LiteralPath $environmentKey -Name $externalVariable
        if ((Test-Path -LiteralPath $handler) -or (Test-Path -LiteralPath $protocol) -or
            (Test-Path -LiteralPath "$extension\OpenWithProgids") -or
            (Get-TestRegistryValue $extension) -cne 'ExistingViewer')
        {
            throw 'Uninstall left a registration or removed the previous default viewer.'
        }
        for ($i = 0; $i -lt 100 -and (Test-Path -LiteralPath $uninstaller); $i++)
        {
            Start-Sleep -Milliseconds 200
        }
        if ((Test-Path -LiteralPath $registration) -or (Test-Path -LiteralPath $custom) -or
            (Get-FileHash -LiteralPath $desktop).Hash -ne $personalLinkHash -or (Test-Path -LiteralPath $menu) -or @(Get-ChildItem -LiteralPath $destination -Force).Count -ne 1 -or
            [IO.File]::ReadAllText($personal) -ne 'mine' -or [IO.File]::ReadAllText($profileFile) -ne 'preserve')
        {
            throw 'Uninstall left owned state or removed personal data.'
        }
        Remove-Item -LiteralPath $desktop
        Remove-Item -LiteralPath $personal
        [IO.Directory]::Delete($destination)
        [pscustomobject]@{ Scope = $Scope; MigratedNSIS = $migrate; Upgrade = $true; Uninstall = $true }
    }
}
finally
{
    foreach ($name in @($homeVariable, $externalVariable))
    {
        Remove-ItemProperty -LiteralPath $environmentKey -Name $name -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $pending)
    {
        Remove-ItemProperty -LiteralPath $pending -Name "Pending-$id" -ErrorAction SilentlyContinue
    }
    foreach ($path in @($registration, $custom, $desktop, $menu, $destination, $unsafe, $workspace, $profileRoot, $handler, $extension, $protocol, $runtime))
    {
        if (Test-Path -LiteralPath $path)
        {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }
    if (!$customParentExists -and (Test-Path -LiteralPath $customParent))
    {
        $parentKey = Get-Item -LiteralPath $customParent
        if ($parentKey.ValueCount -eq 0 -and $parentKey.SubKeyCount -eq 0)
        {
            Remove-Item -LiteralPath $customParent
        }
    }
}
