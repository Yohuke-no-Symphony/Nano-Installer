#Requires -Version 7.2

function Assert-NanoFile([string] $Path)
{
    if (!(Test-Path -LiteralPath $Path -PathType Leaf) -or !(Get-Item -LiteralPath $Path).Length)
    {
        throw "Expected a non-empty file: $Path"
    }
}

function Assert-NanoLocalization([string] $Studio)
{
    $folder = Join-Path $Studio 'i18n'
    $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $encoding = [Text.UTF8Encoding]::new($false, $true)
    $reference = $null
    foreach ($id in 'en-US','zh-CN','ja-JP') { Assert-NanoFile "$folder/$id.json" }
    $files = Get-ChildItem -LiteralPath $folder -File -Filter '*.json' | Sort-Object { $_.Name -cne 'en-US.json' }, Name
    foreach ($file in $files)
    {
        $json = $null
        try
        {
            $json = [Text.Json.JsonDocument]::Parse($encoding.GetString([IO.File]::ReadAllBytes($file.FullName)))
            $root = $json.RootElement
            $fields = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            foreach ($field in $root.EnumerateObject())
            {
                if (!$fields.Add($field.Name)) { throw "Duplicate field: $($field.Name)" }
            }
            $name = $root.GetProperty('LanguageName').GetString()
            $id = $root.GetProperty('LanguageID').GetString()
            if ([string]::IsNullOrWhiteSpace($name) -or [string]::IsNullOrWhiteSpace($id) -or $id -eq 'system' -or
                $id -cne $file.BaseName -or [Globalization.CultureInfo]::GetCultureInfo($id).Name -cne $id -or !$ids.Add($id))
            {
                throw 'Expected a unique culture identifier matching the filename and a non-empty language name.'
            }
            $keys = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
            foreach ($entry in $root.GetProperty('Strings').EnumerateObject())
            {
                $text = $entry.Value.GetString()
                if ([string]::IsNullOrWhiteSpace($entry.Name) -or [string]::IsNullOrWhiteSpace($text))
                {
                    throw 'Empty translation key or value.'
                }
                $slots = @([regex]::Matches($text, '(?<!\{)\{(\d+)(?:[,:][^}]*)?\}') |
                    ForEach-Object { $_.Groups[1].Value } | Sort-Object)
                $signature = $slots -join ','
                $null = [string]::Format([cultureinfo]::InvariantCulture, $text, [object[]]::new($slots.Count))
                if (!$keys.TryAdd($entry.Name, $signature)) { throw "Duplicate translation: $($entry.Name)" }
                if ($null -ne $reference -and (!$reference.ContainsKey($entry.Name) -or $reference[$entry.Name] -cne $signature))
                {
                    throw "Unexpected key or mismatched format arguments: $($entry.Name)"
                }
            }
            if ($keys.Count -eq 0 -or ($null -ne $reference -and $keys.Count -ne $reference.Count))
            {
                throw 'Incomplete translation dictionary.'
            }
            if ($null -eq $reference) { $reference = $keys }
        }
        catch { throw "Invalid language pack '$($file.FullName)': $($_.Exception.Message)" }
        finally { if ($null -ne $json) { $json.Dispose() } }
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

function Get-NanoSourceDigest([string] $Root, [switch] $DependenciesOnly)
{
    $digest = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    try
    {
        $parts = @('src','global.json','Directory.Build.props','Directory.Build.targets','Directory.Packages.props')
        if ($DependenciesOnly) { $parts += 'NuGet.Config','scripts/publish/NanoInstaller.Dependencies.ps1' }
        else { $parts += 'native','assets','templates' }
        foreach ($part in $parts)
        {
            $inputRoot = Join-Path $Root $part
            if (!(Test-Path -LiteralPath $inputRoot)) { continue }
            foreach ($file in Get-ChildItem -LiteralPath $inputRoot -File -Recurse | Sort-Object FullName)
            {
                $relative = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\','/')
                if ($relative -match '/(obj|bin)/') { continue }
                if ($DependenciesOnly -and $relative.StartsWith('src/') -and
                    $file.Extension -notin '.csproj','.props','.targets' -and $file.Name -notin 'NuGet.Config','packages.lock.json') { continue }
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
    $restore = Join-Path (Get-NanoDependencyDirectory $Context) 'restore.json'
    if (!$Context.SkipBuild) { Assert-NanoDependencyState $Context $Components $restore }
    $cache = "$root/artifacts/publish-cache/$($Context.Rid)/$($Context.Configuration)"
    $signature = [ordered]@{
        ProductVersion = $identity.ProductVersion; FileVersion = $identity.FileVersion
        ReleaseTag = $identity.ReleaseTag; GitSha = $identity.GitSha; GitDirty = $identity.GitDirty
        Configuration = $Context.Configuration; Rid = $Context.Rid; SourceDigest = Get-NanoSourceDigest $root
        RestoreDigest = if ([IO.File]::Exists($restore)) { (Get-FileHash -LiteralPath $restore -Algorithm SHA256).Hash }
    } | ConvertTo-Json -Compress
    foreach ($component in $Components)
    {
        $target = "$Build/$component"
        $cached = "$cache/$component"
        if ($Context.SkipBuild)
        {
            if (!(Test-Path -LiteralPath "$cached/cache.json")) { throw "Missing $component cache. Run without -SkipBuild." }
            $stamp = Get-Content -LiteralPath "$cached/cache.json" -Raw | ConvertFrom-Json
            if ($stamp.Identity -cne $signature) { throw "Mismatched $component build identity. Run without -SkipBuild." }
            $inventory = @(Get-NanoInventory "$cached/files")
            if ((ConvertTo-Json -InputObject $inventory -Compress) -cne (ConvertTo-Json -InputObject $stamp.Files -Compress))
            {
                throw "Corrupted $component cache."
            }
            Copy-Item -LiteralPath "$cached/files" -Destination $target -Recurse
            continue
        }
        Write-Information "Publishing $component ($($Context.Rid), $($Context.Configuration), --no-restore)..." -InformationAction Continue
        $arguments = @('publish', "$root/src/NanoInstaller.$component", '--no-restore', '-o', $target,
            '-p:DebugType=None', '-p:DebugSymbols=false',
            "-p:Version=$($identity.ProductVersion)", "-p:InformationalVersion=$($identity.ProductVersion)",
            "-p:FileVersion=$($identity.FileVersion)", "-p:AssemblyVersion=$($identity.AssemblyVersion)",
            '-p:IncludeSourceRevisionInInformationalVersion=false')
        $arguments += Get-NanoBuildArgument $Context $component
        try { $null = Invoke-NanoCommand dotnet $arguments $root }
        catch
        {
            if ($_.Exception.Message -match 'NETSDK(1004|1047|1064|1112)\b')
            {
                throw "Run ./install-dependency.ps1 -Configuration $($Context.Configuration). $($_.Exception.Message)"
            }
            throw
        }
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
    [ordered]@{
        protocol = 2
        version = $ProductVersion
        capabilities = @('expressions', 'uninstallActions', 'windowsIntegration', 'licenseFiles', 'environmentVariables', 'urlProtocols', 'prerequisites')
        files = $hashes
    } | ConvertTo-Json -Depth 4 |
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
