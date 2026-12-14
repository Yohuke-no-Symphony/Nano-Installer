#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('win-x64','osx-arm64','osx-x64')][string] $RuntimeIdentifier,
    [ValidateSet('Debug','Release')][string] $Configuration = 'Release',
    [string] $Tag,
    [version] $Version,
    [Alias('-force')][switch] $Force,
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

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
try
{
    Import-Module (Join-Path $PSScriptRoot 'scripts/publish/NanoInstaller.Release.psm1') -Force
    Invoke-NanoPublish -RepositoryRoot $PSScriptRoot @PSBoundParameters
}
catch
{
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
