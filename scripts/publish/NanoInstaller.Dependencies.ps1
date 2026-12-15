#Requires -Version 7.2

$script:nativeComponents = 'Bootstrap','Uninstall','Setup'

function Get-NanoRuntimeIdentifier([string] $RuntimeIdentifier)
{
    $rid = Get-NanoHostRid
    if ($rid -eq 'win-arm64') { $rid = 'win-x64' }
    if ($rid -notin 'osx-arm64','osx-x64','win-x64' -or ($RuntimeIdentifier -and $rid -ne $RuntimeIdentifier))
    {
        throw "Unsupported host or cross-platform target: $rid -> $RuntimeIdentifier."
    }
    return $rid
}

function Get-NanoComponent([string] $Rid, [switch] $UseTemplates, [switch] $TemplatesOnly)
{
    'Cli'
    if ($Rid -eq 'win-x64' -and !$UseTemplates) { $script:nativeComponents }
    if (!$TemplatesOnly) { 'Studio' }
}

function Get-NanoDependencyDirectory([hashtable] $Context)
{
    Join-Path $Context.Root 'artifacts' 'dependencies' $Context.Rid $Context.Configuration
}

function Get-NanoBuildFlavor([string] $Component)
{
    if ($Component -in $script:nativeComponents) { return 'aot' }
    return 'managed'
}

function Get-NanoBuildArgument([hashtable] $Context, [string] $Component)
{
    $flavor = Get-NanoBuildFlavor $Component
    $artifacts = Join-Path (Get-NanoDependencyDirectory $Context) $flavor
    "-p:ArtifactsPath=$artifacts"
    "-p:NuGetLockFilePath=obj/publish.$($Context.Rid).$($Context.Configuration).$flavor.lock.json"
    "-p:Configuration=$($Context.Configuration)"
    "-p:RuntimeIdentifier=$($Context.Rid)"
    '-p:SelfContained=true'
    '-p:UseSharedCompilation=false'
    '-p:UsedAvaloniaProducts='
    "-m:$($Context.Jobs)"
    '-nr:false'
    if ($flavor -eq 'aot') { '-p:PublishAot=true','-p:IlcTreatWarningsAsErrors=true' }
}

function Get-NanoDependencyIdentity([hashtable] $Context)
{
    try { $sdk = Invoke-NanoCommand dotnet @('--version') $Context.Root }
    catch { throw "Install a .NET SDK compatible with global.json. $($_.Exception.Message)" }
    [ordered]@{
        Root = $Context.Root
        Sdk = $sdk
        Packages = $env:NUGET_PACKAGES
        Inputs = Get-NanoSourceDigest $Context.Root -DependenciesOnly
    } | ConvertTo-Json -Compress
}

function Assert-NanoDependencyState([hashtable] $Context, [string[]] $Components, [string] $Stamp)
{
    $directory = Get-NanoDependencyDirectory $Context
    $hint = "Run ./install-dependency.ps1 -Configuration $($Context.Configuration)."
    if (![IO.File]::Exists($Stamp) -or [IO.File]::ReadAllText($Stamp) -cne (Get-NanoDependencyIdentity $Context))
    {
        throw "Missing or outdated dependencies for $($Context.Rid). $hint"
    }
    foreach ($component in $Components)
    {
        $flavor = Get-NanoBuildFlavor $component
        $assets = Join-Path $directory $flavor 'obj' "NanoInstaller.$component" 'project.assets.json'
        if (![IO.File]::Exists($assets)) { throw "Missing $component dependencies. $hint" }
    }
}

function Invoke-NanoDependencyInstall
{
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $RepositoryRoot,
        [string] $RuntimeIdentifier,
        [ValidateSet('Debug','Release')][string] $Configuration = 'Release',
        [ValidateRange(1,128)][int] $Jobs = 2,
        [string] $NsisPath,
        [string] $NuGetSource
    )
    $root = (Resolve-Path -LiteralPath $RepositoryRoot).ProviderPath
    $rid = Get-NanoRuntimeIdentifier $RuntimeIdentifier
    $context = @{ Root = $root; Rid = $rid; Configuration = $Configuration; Jobs = $Jobs }
    $windows = $rid -eq 'win-x64'
    if (!$windows -and $NsisPath) { throw '-NsisPath requires Windows.' }
    try { $null = Invoke-NanoCommand git @('--version') $root }
    catch { throw "Install Git and make it available on PATH. $($_.Exception.Message)" }
    $identity = Get-NanoDependencyIdentity $context
    $cmake = @('-S', (Join-Path $root 'native'), '-B', (Join-Path $root 'artifacts' 'codec'), '-DCMAKE_BUILD_TYPE=Release')
    if ($windows)
    {
        $cmake += '-A','x64'
        $null = Get-NanoNsisCompiler $root $NsisPath -Optional:(!$NsisPath)
    }
    try { $null = Invoke-NanoCommand cmake $cmake $root }
    catch
    {
        $tools = if ($windows) { 'Visual Studio Desktop development with C++ and Windows SDK' } else { 'Xcode Command Line Tools' }
        throw "Install CMake 3.20+ and $tools. $($_.Exception.Message)"
    }
    $directory = [IO.Directory]::CreateDirectory((Get-NanoDependencyDirectory $context))
    $stamp = Join-Path $directory.FullName 'restore.json'
    [IO.File]::Delete($stamp)
    foreach ($component in Get-NanoComponent $rid)
    {
        Write-Information "Restoring $component ($rid, $Configuration)..." -InformationAction Continue
        $arguments = @('restore', "$root/src/NanoInstaller.$component", '--force', '-p:NuGetAudit=true')
        $arguments += Get-NanoBuildArgument $context $component
        if ($NuGetSource) { $arguments += '--source',$NuGetSource }
        $null = Invoke-NanoCommand dotnet $arguments $root
    }
    [IO.File]::WriteAllText($stamp, $identity)
    Write-Information "Dependencies ready for $rid ($Configuration)." -InformationAction Continue
}
