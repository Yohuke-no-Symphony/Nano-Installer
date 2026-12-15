#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('win-x64','osx-arm64','osx-x64')][string] $RuntimeIdentifier,
    [ValidateSet('Debug','Release')][string] $Configuration = 'Release',
    [ValidateRange(1,128)][int] $Jobs = 2,
    [string] $NsisPath,
    [string] $NuGetSource
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
try
{
    Import-Module (Join-Path $PSScriptRoot 'scripts/publish/NanoInstaller.Release.psm1') -Force
    Invoke-NanoDependencyInstall -RepositoryRoot $PSScriptRoot @PSBoundParameters
}
catch
{
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
