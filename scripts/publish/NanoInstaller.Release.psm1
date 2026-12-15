#Requires -Version 7.2
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/NanoInstaller.Version.ps1"
. "$PSScriptRoot/NanoInstaller.Components.ps1"
. "$PSScriptRoot/NanoInstaller.Dependencies.ps1"
. "$PSScriptRoot/NanoInstaller.Packages.ps1"

function Get-NanoHostRid
{
    [Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
}

function Invoke-NanoCommand
{
    param([string] $File, [string[]] $Arguments, [string] $Directory)
    $disableUpdates = $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE
    Push-Location -LiteralPath $Directory
    try
    {
        if ($File -eq 'dotnet') { $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true' }
        $output = & $File @Arguments
        if ($LASTEXITCODE -ne 0) { throw "$File failed (exit $LASTEXITCODE). $($output -join [Environment]::NewLine)" }
        return ($output -join [Environment]::NewLine).Trim()
    }
    finally
    {
        if ($File -eq 'dotnet') { $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = $disableUpdates }
        Pop-Location
    }
}

function Invoke-NanoPublish
{
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $RepositoryRoot,
        [switch] $Release,
        [string] $RuntimeIdentifier,
        [ValidateSet('Debug','Release')][string] $Configuration = 'Release',
        [string] $Tag,
        [version] $Version,
        [switch] $Force,
        [switch] $SkipBuild,
        [ValidateRange(1,128)][int] $Jobs = 2,
        [Alias('Output')][string] $OutputDirectory,
        [string] $SigningIdentity = '-',
        [string] $NsisPath,
        [string] $Templates,
        [string] $NuGetSource,
        [switch] $TemplatesOnly,
        [switch] $Preview,
        [switch] $CreateDmg,
        [switch] $CreateInstaller
    )
    $root = (Resolve-Path -LiteralPath $RepositoryRoot).ProviderPath
    if ($NuGetSource) { throw 'Use -NuGetSource with ./install-dependency.ps1 before publishing.' }
    $rid = Get-NanoRuntimeIdentifier $RuntimeIdentifier
    $windows = $rid -eq 'win-x64'
    if ($Release -and ($Preview -or $TemplatesOnly)) { throw 'Use publish.ps1 for development modes.' }
    if ($Release) { $CreateInstaller = $windows; $CreateDmg = !$windows }
    if ($CreateDmg -and $windows) { throw 'DMG creation requires macOS.' }
    if ($CreateInstaller -and !$windows) { throw 'NSIS installation packages require Windows.' }
    if ($TemplatesOnly -and (!$windows -or $Templates -or $CreateInstaller)) { throw 'Generate fresh templates on Windows only.' }
    if ($Preview -and ($windows -or $Templates)) { throw 'Preview is macOS only and omits Windows templates.' }
    if (!$windows -and !$Templates -and !$Preview) { throw 'Supply -Templates or select -Preview on macOS.' }
    if ($NsisPath -and !$CreateInstaller) { throw '-NsisPath requires Windows installer creation.' }
    if ($windows -and $SigningIdentity -ne '-') { throw '-SigningIdentity is a macOS code signing option.' }
    if ($Preview) { $CreateDmg = $true }
    if ($Templates)
    {
        $Templates = (Resolve-Path -LiteralPath $Templates).ProviderPath
        if (!(Test-Path -LiteralPath "$Templates/template.json" -PathType Leaf)) { throw 'Expected a Windows template directory.' }
    }
    $identity = Get-NanoVersion -RepositoryRoot $root -Release:$Release -Tag $Tag -Version $Version -Force:$Force
    $id = [DateTime]::UtcNow.ToString("yyyyMMdd-HHmmssfff'Z'", [cultureinfo]::InvariantCulture) + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
    $kind = if ($Release) { 'releases' } else { 'publish' }
    $destination = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory, $PWD.Path) } else { "$root/artifacts/$kind/$rid/$id" }
    $destination = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($destination))
    if (Test-Path -LiteralPath $destination) { throw "Output directory already exists: $destination" }
    $compiler = if ($CreateInstaller) { Get-NanoNsisCompiler $root $NsisPath }
    $context = @{
        Root = $root; Rid = $rid; Configuration = $Configuration; Identity = $identity
        SkipBuild = $SkipBuild; Jobs = $Jobs
    }
    $parent = Split-Path $destination
    $stage = [IO.Directory]::CreateDirectory((Join-Path $parent ".nano-$id"))
    try
    {
        $output = $stage.CreateSubdirectory('output').FullName
        $build = $stage.CreateSubdirectory('build').FullName
        $components = @(Get-NanoComponent $rid -UseTemplates:([bool]$Templates) -TemplatesOnly:$TemplatesOnly)
        Invoke-NanoBuild $context $components $build
        if ($windows -and !$Templates) { $Templates = New-NanoTemplate $build $identity.ProductVersion }
        $cliName = if ($windows) { 'nano-installer.exe' } else { 'nano-installer' }
        if ($Templates) { Assert-NanoCli "$build/Cli/$cliName" $identity.ProductVersion $root -Templates $Templates }
        if ($TemplatesOnly)
        {
            [IO.Directory]::Move($Templates, "$output/win-x64")
        }
        else
        {
            $studio = if ($windows) { "$output/NanoInstaller" } else { "$output/Nano Installer Studio.app/Contents/MacOS" }
            [IO.Directory]::CreateDirectory((Split-Path $studio)) | Out-Null
            [IO.Directory]::Move("$build/Studio", $studio)
            Assert-NanoLocalization $studio
            if ($Templates) { Copy-Item -LiteralPath $Templates -Destination "$studio/templates/win-x64" -Recurse }
            if ($windows)
            {
                [IO.Directory]::Move("$build/Cli", "$studio/cli")
                $cli = "$studio/cli/$cliName"
                Assert-NanoFile "$studio/NanoInstaller.Studio.exe"
            }
            else
            {
                foreach ($file in Get-ChildItem -LiteralPath "$build/Cli" -File)
                {
                    if (!(Test-Path -LiteralPath "$studio/$($file.Name)")) { Copy-Item -LiteralPath $file.FullName -Destination $studio }
                }
                $cli = "$studio/$cliName"
                Assert-NanoFile "$studio/NanoInstaller.Studio"
                Set-NanoAppBundle $context $studio $SigningIdentity
            }
            Assert-NanoCli $cli $identity.ProductVersion $root -Preview:$Preview
            Assert-NanoFile "$studio/templates/Default.nsiw"
            $null = Invoke-NanoCommand $cli @('validate', "$studio/templates/Default.nsiw", '--syntax-only') $root
            if ($CreateInstaller) { New-NanoInstaller $context $studio $output $stage.FullName $compiler }
            if ($CreateDmg) { New-NanoDiskImage $context $output $stage.FullName -Preview:$Preview }
        }
        $manifest = [ordered]@{
            SchemaVersion = 1; RuntimeIdentifier = $rid; Configuration = $Configuration
            TemplateProtocol = 2; LayoutVersions = @(1,2); TemplatesIncluded = !$Preview
            TemplatesOnly = [bool]$TemplatesOnly; Preview = [bool]$Preview
            NsisVersion = if ($compiler) { $compiler.Version } else { $null }
            Files = @(Get-NanoInventory $output)
        }
        foreach ($property in $identity.PSObject.Properties) { $manifest[$property.Name] = $property.Value }
        $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$output/package-manifest.json" -Encoding utf8NoBOM
        [IO.Directory]::Move($output, $destination)
        return $destination
    }
    finally
    {
        $stage.Delete($true)
    }
}

Export-ModuleMember -Function Invoke-NanoPublish,Invoke-NanoDependencyInstall
