#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Project,
    [Parameter(Mandatory)][string] $Payload,
    [string] $Cli = 'nano-installer',
    [string] $Templates,
    [string] $MakeNsis = 'makensis',
    [string[]] $Define = @(),
    [switch] $EnforceBudget
)
$ErrorActionPreference = 'Stop'
$Payload = (Resolve-Path -LiteralPath $Payload).Path
$root = [IO.Directory]::CreateTempSubdirectory('nano-measure-')
try
{
    $parameters = @('build', $Project, '--define', "Payload=$Payload", '--output', $root.FullName, '--json')
    if ($Templates) { $parameters += @('--templates', $Templates) }
    foreach ($pair in $Define) { $parameters += @('--define', $pair) }
    $nano = & $Cli @parameters | ConvertFrom-Json
    if ($LASTEXITCODE) { throw 'Nano build failed.' }
    $package = & $Cli inspect $nano.path --json | ConvertFrom-Json
    if ($LASTEXITCODE) { throw 'Package inspection failed.' }
    $contents = $root.CreateSubdirectory('app').FullName
    [long] $inputBytes = 0
    $count = 0
    foreach ($file in $package.files)
    {
        if ($file.path -eq 'Uninstall.exe') { continue }
        $source = Join-Path $Payload $file.path
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $file.sha256)
        {
            throw "Comparison requires a matching, unmodified payload at $($file.path)."
        }
        $copy = Join-Path $contents $file.path
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy)) | Out-Null
        Copy-Item -LiteralPath $source -Destination $copy
        $inputBytes += $file.size
        $count++
    }
    if (!$inputBytes) { throw 'No input files.' }
    $command = if ($IsWindows) { '/V2' } else { '-V2' }
    $sizes = @{}
    foreach ($variant in 'empty','full')
    {
        $script = @('Unicode true', 'RequestExecutionLevel user', 'SetCompressor /SOLID lzma',
            "OutFile `"$variant.exe`"", 'Section', 'SetOutPath "$INSTDIR"')
        if ($variant -eq 'full') { $script += 'File /r "app\*"' }
        $script += 'SectionEnd'
        $path = Join-Path $root.FullName "$variant.nsi"
        $script | Set-Content -LiteralPath $path -Encoding utf8NoBOM
        $timer = [Diagnostics.Stopwatch]::StartNew()
        & $MakeNsis $command $path | Out-Host
        $timer.Stop()
        if ($LASTEXITCODE) { throw 'NSIS baseline failed.' }
        $sizes[$variant] = (Get-Item -LiteralPath (Join-Path $root.FullName "$variant.exe")).Length
    }
    [pscustomobject]@{
        Files = $count
        InputBytes = $inputBytes
        NanoPayloadBytes = $nano.payloadBytes
        NanoPayloadPercent = [Math]::Round(100 * $nano.payloadBytes / $inputBytes, 2)
        NanoBuildAndVerifyMs = $nano.elapsedMs
        NanoOverheadBytes = $nano.overheadBytes
        NanoTotalBytes = $nano.bytes
        NsisMinimalTotalBytes = $sizes.full
        NsisEstimatedPayloadBytes = $sizes.full - $sizes.empty
        NsisEstimatedPayloadPercent = [Math]::Round(100 * ($sizes.full - $sizes.empty) / $inputBytes, 2)
        NsisCompileMs = $timer.ElapsedMilliseconds
    }
    if ($EnforceBudget -and $nano.overheadBytes -gt 20MB) { throw 'Installer overhead exceeds 20 MiB.' }
}
finally { $root.Delete($true) }
