#Requires -Version 7.2
[CmdletBinding()]
param(
    [string] $Templates,
    [switch] $TemplatesOnly,
    [switch] $Preview,
    [string] $Output,
    [string] $NuGetSource,
    [string] $NsisPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$options = @{} + $PSBoundParameters
if (!$TemplatesOnly -and !$Preview)
{
    if ($IsWindows) { $options.CreateInstaller = $true }
    if ($IsMacOS) { $options.CreateDmg = $true }
}
& (Join-Path $PSScriptRoot '../publish.ps1') @options
if (!$?) { exit 1 }
