#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('Install','Uninstall')][string] $Mode,
    [ValidateSet('CurrentUser','AllUsers')][string] $Scope,
    [string] $Root,
    [ValidateRange(-1,1)][int] $Desktop,
    [ValidateRange(-1,1)][int] $AddPath,
    [string] $ProductVersion,
    [version] $FileVersion,
    [int] $EstimatedSize
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-SuiteLocation([string] $Path)
{
    $item = [IO.FileInfo]::new($Path)
    while ($null -ne $item)
    {
        if (([IO.Directory]::Exists($item.FullName) -or [IO.File]::Exists($item.FullName)) -and
            ([IO.File]::GetAttributes($item.FullName) -band [IO.FileAttributes]::ReparsePoint))
        {
            throw "Refusing reparse point: $($item.FullName)"
        }
        if ($item -is [IO.FileInfo]) { $item = $item.Directory } else { $item = $item.Parent }
    }
}

function Assert-SuiteProtected([IO.FileSystemInfo] $Item)
{
    if ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $($Item.FullName)" }
    $trusted = @('S-1-5-32-544','S-1-5-18','S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464')
    $acl = Get-Acl -LiteralPath $Item.FullName
    $sid = [Security.Principal.SecurityIdentifier]
    $writes = [Security.AccessControl.FileSystemRights]'Write,ChangePermissions,TakeOwnership,Delete,DeleteSubdirectoriesAndFiles'
    if ($acl.GetOwner($sid).Value -notin $trusted) { throw "Untrusted owner: $($Item.FullName)" }
    foreach ($rule in $acl.GetAccessRules($true, $true, $sid))
    {
        if ($rule.AccessControlType -eq 'Allow' -and ($rule.FileSystemRights -band $writes) -and
            !($rule.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) -and
            $rule.IdentityReference.Value -notin $trusted)
        {
            throw "A protected installation path is required: $($Item.FullName)"
        }
    }
}

function Assert-SuiteTree([IO.DirectoryInfo] $Folder)
{
    Assert-SuiteProtected $Folder
    foreach ($item in $Folder.EnumerateFileSystemInfos())
    {
        if ($item -is [IO.DirectoryInfo]) { Assert-SuiteTree $item } else { Assert-SuiteProtected $item }
    }
}

function Resolve-SuitePath([string] $Directory, [string] $Relative)
{
    if ($Relative -match '[\x00-\x1f\\:*?"<>|]' -or $Relative -eq '.nano-suite.json') { throw "Invalid file: $Relative" }
    foreach ($segment in $Relative.Split('/'))
    {
        if (!$segment -or $segment.EndsWith('.') -or $segment.EndsWith(' ')) { throw "Invalid segment: $Relative" }
    }
    $target = [IO.Path]::GetFullPath([IO.Path]::Combine($Directory, $Relative))
    Assert-SuiteLocation $target
    return $target
}

function Test-SuiteOwnership([string] $Path, [string] $Hash, [bool] $Replacing)
{
    Assert-SuiteLocation $Path
    if (![IO.File]::Exists($Path)) { return $false }
    if ($Hash -and (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -eq $Hash)
    {
        $probe = [IO.File]::Open($Path, 'Open', 'Read', 'None')
        $probe.Dispose()
        return $true
    }
    if ($Replacing) { throw "Refusing to overwrite an unowned or modified file: $Path" }
    return $false
}

function Get-SuitePathChange([string] $Existing, [string] $Directory, [bool] $Enabled, [bool] $Owned)
{
    $parts = [Collections.Generic.List[string]]::new()
    $found = $false
    if ($Existing.Length)
    {
        foreach ($part in $Existing.Split(';'))
        {
            if (!$found -and $part.Trim().Trim('"').TrimEnd('\') -eq $Directory)
            {
                $found = $true
                if (!$Enabled -and $Owned) { continue }
            }
            $parts.Add($part)
        }
    }
    if ($Enabled -and !$found) { $parts.Add($Directory) }
    $value = $parts -join ';'
    if ($value.Length -gt 32766) { throw 'The resulting PATH is too long.' }
    return @{ Value = $value; Owned = $Enabled -and ($Owned -or !$found) }
}

function Get-SuiteRegistrySnapshot($Hive, [string] $Subkey, [string[]] $Names)
{
    $values = @{}
    $key = $Hive.OpenSubKey($Subkey)
    if ($key)
    {
        try
        {
            foreach ($name in $Names)
            {
                if ($key.GetValueNames() -contains $name)
                {
                    $values[$name] = @($key.GetValue($name, $null, 'DoNotExpandEnvironmentNames'), $key.GetValueKind($name))
                }
            }
        }
        finally { $key.Dispose() }
    }
    return $values
}

function Set-SuiteRegistration
{
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'Low')]
    param($Hive, [string] $Subkey, [string[]] $Names, [hashtable] $Values)
    if (!$PSCmdlet.ShouldProcess($Subkey, 'Update owned registry values')) { throw 'Registry update cancelled.' }
    $key = $Hive.CreateSubKey($Subkey)
    try
    {
        foreach ($name in $Names)
        {
            if ($Values.ContainsKey($name))
            {
                $key.SetValue($name, $Values[$name][0], $Values[$name][1])
            }
            else { $key.DeleteValue($name, $false) }
        }
        $empty = !$key.ValueCount -and !$key.SubKeyCount
    }
    finally { $key.Dispose() }
    if ($empty) { $Hive.DeleteSubKey($Subkey, $false) }
}

function Get-SuiteShortcutMap([string] $Directory, [bool] $Machine)
{
    $programs = if ($Machine) { 'CommonPrograms' } else { 'Programs' }
    $desktopFolder = if ($Machine) { 'CommonDesktopDirectory' } else { 'DesktopDirectory' }
    $menu = Join-Path ([Environment]::GetFolderPath($programs)) 'Nano Installer'
    $entry = "$Directory\NanoInstaller.Studio.exe"
    return @{
        Studio = @{ Path = "$menu\Nano Installer Studio.lnk"; Target = $entry }
        Uninstall = @{ Path = "$menu\Uninstall.lnk"; Target = "$Directory\Uninstall.exe" }
        Desktop = @{ Path = [IO.Path]::Combine([Environment]::GetFolderPath($desktopFolder), 'Nano Installer Studio.lnk'); Target = $entry }
    }
}

function Invoke-SuiteTransaction
{
    param([string] $Mode, [string] $Scope, [string] $Root, [int] $Desktop, [int] $AddPath,
        [string] $ProductVersion, [version] $FileVersion, [int] $EstimatedSize)

    $machine = $Scope -eq 'AllUsers'
    $install = $Mode -eq 'Install'
    $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if (!$Root -or !$Mode -or !$Scope -or ![Environment]::Is64BitProcess -or
        $machine -ne $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))
    {
        throw 'Run a current-user installation without elevation. All users requires administrator privileges.'
    }
    $directory = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($directory -notmatch '^[A-Za-z]:\\[^\\]' -or $directory.Substring(2) -match '[:;%]' -or
        ($machine -and $directory -ne [IO.Path]::Combine([Environment]::GetFolderPath('ProgramFiles'), 'Nano Installer')))
    {
        throw 'Invalid installation directory.'
    }
    Assert-SuiteLocation $directory
    if ($machine)
    {
        Assert-SuiteProtected ([IO.DirectoryInfo]::new([Environment]::GetFolderPath('ProgramFiles')))
        if ([IO.Directory]::Exists($directory)) { Assert-SuiteTree ([IO.DirectoryInfo]::new($directory)) }
    }
    foreach ($folder in 'Windows','ProgramFiles','ProgramFilesX86','UserProfile','DesktopDirectory','LocalApplicationData','CommonApplicationData')
    {
        if ($directory -eq [Environment]::GetFolderPath($folder)) { throw 'Choose a dedicated installation directory.' }
    }
    $statePath = "$directory\.nano-suite.json"
    Assert-SuiteLocation $statePath
    $hive = if ($machine) { [Microsoft.Win32.Registry]::LocalMachine } else { [Microsoft.Win32.Registry]::CurrentUser }
    $other = if ($machine) { [Microsoft.Win32.Registry]::CurrentUser } else { [Microsoft.Win32.Registry]::LocalMachine }
    $key = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\NanoInstaller'
    $environmentKey = if ($machine) { 'SYSTEM\CurrentControlSet\Control\Session Manager\Environment' } else { 'Environment' }
    $fields = @('DisplayName','DisplayVersion','Publisher','InstallLocation','DisplayIcon','UninstallString',
        'QuietUninstallString','NoModify','NoRepair','EstimatedSize','StateHash','DesktopShortcut','AddToPath')
    $previous = Get-SuiteRegistrySnapshot $hive $key $fields
    $opposite = Get-SuiteRegistrySnapshot $other $key @('InstallLocation')
    if ($opposite.ContainsKey('InstallLocation') -and $opposite.InstallLocation[0] -eq $directory)
    {
        throw 'The directory is registered in another scope.'
    }

    $oldFiles = @{}
    $oldLinks = @{}
    $ownedPath = $false
    $updated = $previous.Count -gt 0
    if ($updated)
    {
        if (!$previous.ContainsKey('InstallLocation') -or $previous.InstallLocation[0] -ne $directory -or
            !$previous.ContainsKey('StateHash') -or !(Test-SuiteOwnership $statePath $previous.StateHash[0] $true))
        {
            throw 'The installation location or ownership record is inconsistent.'
        }
        $state = [IO.File]::ReadAllText($statePath) | ConvertFrom-Json
        if ($state.Schema -ne 1 -or $state.Scope -ne $Scope -or $state.Directory -ne $directory -or
            ($install -and [version]$state.FileVersion -gt $FileVersion))
        {
            throw 'The installation state does not match or a newer version is installed.'
        }
        foreach ($file in $state.Files)
        {
            $null = Resolve-SuitePath $directory $file.Path
            $oldFiles.Add($file.Path, $file.Sha256)
        }
        foreach ($link in $state.Links) { $oldLinks.Add($link.Id, $link.Sha256) }
        $ownedPath = $state.PathOwned
        if ($AddPath -eq -1) { $AddPath = [int]$state.PathEnabled }
        if ($Desktop -eq -1) { $Desktop = [int]$state.Desktop }
    }
    elseif (!$install -or ([IO.Directory]::Exists($directory) -and (Get-ChildItem -LiteralPath $directory -Force | Select-Object -First 1)))
    {
        throw 'Choose an empty directory for a new installation.'
    }

    $desktopEnabled = $install -and $Desktop -eq 1
    $pathEnabled = $install -and $AddPath -eq 1
    $pathBefore = Get-SuiteRegistrySnapshot $hive $environmentKey @('Path')
    $rawPath = if ($pathBefore.Count) { $pathBefore.Path[0] } else { '' }
    $pathChange = Get-SuitePathChange $rawPath "$directory\cli" $pathEnabled $ownedPath
    $links = Get-SuiteShortcutMap $directory $machine
    $changes = [Collections.Generic.List[object]]::new()
    $incoming = @{}
    $payload = "$PSScriptRoot\payload"
    if ($install)
    {
        foreach ($file in Get-ChildItem -LiteralPath $payload -Recurse -File -Force)
        {
            Assert-SuiteLocation $file.FullName
            $relative = $file.FullName.Substring($payload.Length + 1).Replace('\','/')
            $null = Resolve-SuitePath $directory $relative
            $incoming.Add($relative, $file.FullName)
        }
        foreach ($name in 'NanoInstaller.Studio.exe','Uninstall.exe','cli/nano-installer.exe','templates/win-x64/template.json')
        {
            if (!$incoming.ContainsKey($name)) { throw "Missing application file: $name" }
        }
    }
    $names = @($incoming.Keys) + @($oldFiles.Keys)
    foreach ($name in $names | Sort-Object -Unique)
    {
        $target = Resolve-SuitePath $directory $name
        $replace = $incoming.ContainsKey($name)
        $owned = Test-SuiteOwnership $target $oldFiles[$name] $replace
        if ($owned -or $replace)
        {
            $changes.Add(@{ Path = $target; Source = $incoming[$name]; Name = $name; Owned = $owned; Kind = 'File' })
        }
    }
    foreach ($name in $links.Keys)
    {
        $target = $links[$name].Path
        $replace = $install -and ($name -ne 'Desktop' -or $desktopEnabled)
        if (!$replace -and !$oldLinks.ContainsKey($name)) { continue }
        $owned = Test-SuiteOwnership $target $oldLinks[$name] $replace
        if ($owned -or $replace)
        {
            $changes.Add(@{ Path = $target; Source = $links[$name].Target; Name = $name; Owned = $owned; Kind = 'Link'; Create = $replace })
        }
    }
    $changes.Add(@{ Path = $statePath; Owned = $updated; Kind = 'State' })
    $files = [Collections.Generic.List[object]]::new()
    $shortcuts = [Collections.Generic.List[object]]::new()
    $rollback = [Collections.Generic.Stack[object]]::new()
    $folders = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $registryWritten = $false
    $environmentWritten = $false
    try
    {
        foreach ($change in $changes)
        {
            $target = $change.Path
            $parent = [IO.Path]::GetDirectoryName($target)
            $null = $folders.Add($parent)
            $step = @{ Path = $target; Backup = $null; Created = $false }
            $rollback.Push($step)
            if ($change.Owned)
            {
                $backup = "$PSScriptRoot\$([guid]::NewGuid().ToString('N')).bak"
                [IO.File]::Move($target, $backup)
                $step.Backup = $backup
            }
            if (!$install) { continue }
            if ($change.Kind -eq 'State')
            {
                $value = [ordered]@{
                    Schema = 1; Scope = $Scope; Directory = $directory; FileVersion = "$FileVersion"
                    PathOwned = $pathChange.Owned; PathEnabled = $pathEnabled; Desktop = $desktopEnabled
                    Files = $files.ToArray(); Links = $shortcuts.ToArray()
                }
                $source = "$PSScriptRoot\state.json"
                [IO.File]::WriteAllText($source, ($value | ConvertTo-Json -Depth 5))
            }
            elseif ($change.Kind -eq 'Link')
            {
                if (!$change.Create) { continue }
                $source = "$PSScriptRoot\$($change.Name).lnk"
                $shell = New-Object -ComObject WScript.Shell
                $shortcut = $shell.CreateShortcut($source)
                $shortcut.TargetPath = $change.Source
                $shortcut.WorkingDirectory = $directory
                $shortcut.Save()
            }
            else
            {
                if (!$change.Source) { continue }
                $source = $change.Source
            }
            [IO.Directory]::CreateDirectory($parent) | Out-Null
            $inputStream = [IO.File]::OpenRead($source)
            try
            {
                $destination = [IO.File]::Open($target, 'CreateNew', 'Write', 'None')
                $step.Created = $true
                try { $inputStream.CopyTo($destination) }
                finally { $destination.Dispose() }
            }
            finally { $inputStream.Dispose() }
            $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
            if ($change.Kind -eq 'File') { $files.Add(@{ Path = $change.Name; Sha256 = $hash }) }
            if ($change.Kind -eq 'Link') { $shortcuts.Add(@{ Id = $change.Name; Sha256 = $hash }) }
        }
        $registration = @{}
        if ($install)
        {
            $exe = '"' + $directory + '\Uninstall.exe"'
            $registration = @{
                DisplayName = @('Nano Installer','String'); DisplayVersion = @($ProductVersion,'String')
                Publisher = @('Yohuke no Symphony','String'); InstallLocation = @($directory,'String')
                DisplayIcon = @("$directory\NanoInstaller.Studio.exe,0",'String')
                UninstallString = @("$exe /$Scope",'String'); QuietUninstallString = @("$exe /S /$Scope",'String')
                StateHash = @((Get-FileHash -LiteralPath $statePath).Hash,'String')
                NoModify = @(1,'DWord'); NoRepair = @(1,'DWord'); EstimatedSize = @($EstimatedSize,'DWord')
                DesktopShortcut = @([int]$desktopEnabled,'DWord'); AddToPath = @([int]$pathEnabled,'DWord')
            }
        }
        if ($pathChange.Value -cne $rawPath)
        {
            $environmentWritten = $true
            $kind = if ($pathBefore.Count) { $pathBefore.Path[1] } else { 'ExpandString' }
            $next = if ($pathChange.Value) { @{ Path = @($pathChange.Value,$kind) } } else { @{} }
            Set-SuiteRegistration $hive $environmentKey @('Path') $next
        }
        $registryWritten = $true
        Set-SuiteRegistration $hive $key $fields $registration
    }
    catch
    {
        $failure = $_
        if ($registryWritten)
        {
            try { Set-SuiteRegistration $hive $key $fields $previous } catch { Write-Warning $_ }
        }
        if ($environmentWritten)
        {
            try { Set-SuiteRegistration $hive $environmentKey @('Path') $pathBefore } catch { Write-Warning $_ }
        }
        while ($rollback.Count)
        {
            $step = $rollback.Pop()
            try
            {
                if ($step.Created) { [IO.File]::Delete($step.Path) }
                if ($step.Backup) { [IO.File]::Move($step.Backup, $step.Path) }
            }
            catch { Write-Warning $_ }
        }
        throw $failure
    }
    finally
    {
        foreach ($folder in $folders | Sort-Object Length -Descending)
        {
            $current = $folder
            while ($current -eq $directory -or $current.StartsWith($directory + '\', 'OrdinalIgnoreCase') -or
                $current -eq [IO.Path]::GetDirectoryName($links.Studio.Path))
            {
                try { [IO.Directory]::Delete($current, $false) } catch { break }
                $current = [IO.Path]::GetDirectoryName($current)
            }
        }
    }
}

if ($MyInvocation.InvocationName -ne '.')
{
    $lock = [Threading.Mutex]::new($false, "Global\NanoInstaller.Suite.$Scope")
    try
    {
        if (!$lock.WaitOne(0)) { throw 'An installation is in progress.' }
        try { Invoke-SuiteTransaction $Mode $Scope $Root $Desktop $AddPath $ProductVersion $FileVersion $EstimatedSize }
        finally { $lock.ReleaseMutex() }
    }
    finally { $lock.Dispose() }
}
