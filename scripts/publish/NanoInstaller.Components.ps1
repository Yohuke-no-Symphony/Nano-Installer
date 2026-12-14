#Requires -Version 7.2

function Assert-NanoFile([string] $Path)
{
    if (!(Test-Path -LiteralPath $Path -PathType Leaf) -or !(Get-Item -LiteralPath $Path).Length)
    {
        throw "Expected a non-empty file: $Path"
    }
}

function Get-NanoInventory([string] $Root)
{
    if ((Get-Item -LiteralPath $Root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)
    {
        throw "Symbolic links and reparse points are not supported: $Root"
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -Force | Sort-Object FullName)
    {
        $path = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\','/')
        if (!$seen.Add($path)) { throw "Duplicate destination: $path" }
        if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if (!$file.PSIsContainer)
        {
            [pscustomobject]@{
                Path = $path; Bytes = $file.Length
                Sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            }
        }
    }
}

function Get-NanoSourceDigest([string] $Root)
{
    $digest = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    try
    {
        foreach ($part in 'src','native','assets','templates','global.json','Directory.Build.props','Directory.Build.targets','Directory.Packages.props')
        {
            $inputRoot = Join-Path $Root $part
            if (!(Test-Path -LiteralPath $inputRoot)) { continue }
            foreach ($file in Get-ChildItem -LiteralPath $inputRoot -File -Recurse | Sort-Object FullName)
            {
                $relative = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\','/')
                if ($relative -match '/(obj|bin)/') { continue }
                $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
                $digest.AppendData([Text.Encoding]::UTF8.GetBytes("$relative|$hash"))
            }
        }
        return [Convert]::ToHexString($digest.GetHashAndReset())
    }
    finally { $digest.Dispose() }
}

function Invoke-NanoBuild([hashtable] $Context, [string[]] $Components, [string] $Build)
{
    $root = $Context.Root
    $identity = $Context.Identity
    $cache = "$root/artifacts/publish-cache/$($Context.Rid)/$($Context.Configuration)"
    $signature = [ordered]@{
        ProductVersion = $identity.ProductVersion; FileVersion = $identity.FileVersion
        ReleaseTag = $identity.ReleaseTag; GitSha = $identity.GitSha; GitDirty = $identity.GitDirty
        Configuration = $Context.Configuration; Rid = $Context.Rid; SourceDigest = Get-NanoSourceDigest $root
    } | ConvertTo-Json -Compress
    foreach ($component in $Components)
    {
        $target = "$Build/$component"
        $cached = "$cache/$component"
        if ($Context.SkipBuild)
        {
            if (!(Test-Path -LiteralPath "$cached/cache.json")) { throw "Missing $component cache. Run without -SkipBuild." }
            $stamp = Get-Content -LiteralPath "$cached/cache.json" -Raw | ConvertFrom-Json
            if ($stamp.Identity -cne $signature) { throw "Mismatched $component build identity." }
            $inventory = @(Get-NanoInventory "$cached/files")
            if ((ConvertTo-Json -InputObject $inventory -Compress) -cne (ConvertTo-Json -InputObject $stamp.Files -Compress))
            {
                throw "Corrupted $component cache."
            }
            Copy-Item -LiteralPath "$cached/files" -Destination $target -Recurse
            continue
        }
        $arguments = @('publish', "$root/src/NanoInstaller.$component", '-c', $Context.Configuration,
            '-r', $Context.Rid, '--self-contained','true', '-o', $target, "-m:$($Context.Jobs)",
            '-nr:false', '-p:UseSharedCompilation=false', '-p:NuGetLockFilePath=obj/publish.lock.json',
            '-p:UsedAvaloniaProducts=', '-p:DebugType=None', '-p:DebugSymbols=false',
            "-p:Version=$($identity.ProductVersion)", "-p:InformationalVersion=$($identity.ProductVersion)",
            "-p:FileVersion=$($identity.FileVersion)", "-p:AssemblyVersion=$($identity.AssemblyVersion)",
            '-p:IncludeSourceRevisionInInformationalVersion=false')
        if ($Context.NuGetSource) { $arguments += '--source',$Context.NuGetSource,'-p:NuGetAudit=false' }
        if ($component -in 'Bootstrap','Uninstall','Setup')
        {
            $arguments += '-p:PublishAot=true','-p:IlcTreatWarningsAsErrors=true'
        }
        $null = Invoke-NanoCommand dotnet $arguments $root
        $inventory = @(Get-NanoInventory $target)
        if (!$inventory.Count) { throw "Missing published files for $component." }
        $part = [IO.Directory]::CreateDirectory("$cache/.stage-$([guid]::NewGuid().ToString('N'))")
        try
        {
            Copy-Item -LiteralPath $target -Destination "$($part.FullName)/files" -Recurse
            [ordered]@{ Identity = $signature; Files = $inventory } | ConvertTo-Json -Depth 5 |
                Set-Content -LiteralPath "$($part.FullName)/cache.json" -Encoding utf8NoBOM
            if (Test-Path -LiteralPath $cached) { [IO.Directory]::Delete($cached, $true) }
            [IO.Directory]::Move($part.FullName, $cached)
        }
        finally
        {
            if (Test-Path -LiteralPath $part.FullName) { $part.Delete($true) }
        }
    }
}

function New-NanoTemplate
{
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'Low')]
    param([string] $Build, [string] $ProductVersion)
    if (!$PSCmdlet.ShouldProcess($Build, 'Collect and hash the Windows template')) { throw 'Template creation cancelled.' }
    $folder = [IO.Directory]::CreateDirectory("$Build/win-x64").FullName
    foreach ($component in 'Bootstrap','Uninstall')
    {
        $name = "NanoInstaller.$component.exe"
        Assert-NanoFile "$Build/$component/$name"
        if (Get-ChildItem -LiteralPath "$Build/$component" -File | Where-Object { $_.Extension -in '.dll','.exe' -and $_.Name -ne $name })
        {
            throw "$component contains unexpected dependencies."
        }
        Copy-Item -LiteralPath "$Build/$component/$name" -Destination "$folder/$component.exe"
    }
    Assert-NanoFile "$Build/Setup/NanoInstaller.Setup.exe"
    [IO.Directory]::Move("$Build/Setup", "$folder/runtime")
    $hashes = [ordered]@{}
    foreach ($file in Get-NanoInventory $folder) { $hashes[$file.Path] = $file.Sha256 }
    [ordered]@{ protocol = 2; version = $ProductVersion; files = $hashes } | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath "$folder/template.json" -Encoding utf8NoBOM
    return $folder
}

function Assert-NanoCli([string] $Cli, [string] $ProductVersion, [string] $Root, [string] $Templates, [switch] $Preview)
{
    Assert-NanoFile $Cli
    $arguments = @('--version','--json')
    if ($Templates) { $arguments += '--templates', $Templates }
    $metadata = (Invoke-NanoCommand $Cli $arguments $Root) | ConvertFrom-Json -AsHashtable
    if ($metadata['version'] -cne $ProductVersion -or $metadata['protocol'] -isnot [long] -or $metadata['protocol'] -ne 2 -or
        $metadata['layoutVersions'] -isnot [array] -or $metadata['layoutVersions'] -notcontains 1 -or
        $metadata['layoutVersions'] -notcontains 2 -or @($metadata['layoutVersions'] | Where-Object { $_ -isnot [long] }).Count -or
        $metadata['templateReady'] -isnot [bool] -or $metadata['templateReady'] -eq [bool]$Preview)
    {
        throw "Incompatible CLI version, protocol, layout or template state: $($metadata['error'])"
    }
}
