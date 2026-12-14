#Requires -Version 7.2

function Test-NanoTag([string] $Tag)
{
    if ($Tag -cnotmatch '^rel/(beta|stable)/((?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){3})\z') { return $false }
    $numeric = $null
    if (![version]::TryParse($Matches[2], [ref]$numeric)) { return $false }
    return ($numeric.Major -le 65534 -and $numeric.Minor -le 65534 -and $numeric.Build -le 65534 -and $numeric.Revision -le 65534)
}

function Get-NanoVersion
{
    param([string] $RepositoryRoot, [switch] $Release, [string] $Tag, [version] $Version, [switch] $Force)

    $tagged = $Release -or $Tag -or $null -ne $Version -or $Force
    if ($Force -and !$Tag) { throw 'Test packages require an explicit -Tag.' }
    if ($Tag -and !(Test-NanoTag $Tag)) { throw "Invalid release tag: $Tag" }
    if ($null -ne $Version -and !(Test-NanoTag "rel/stable/$Version")) { throw 'Expected a four-part release version (0-65534).' }
    $sha = ''
    $dirty = $false
    $count = 0
    if ($tagged -or (Test-Path -LiteralPath "$RepositoryRoot/.git"))
    {
        $sha = Invoke-NanoCommand git @('rev-parse','HEAD') $RepositoryRoot
        if ($sha -notmatch '^(?:[a-f0-9]{40}|[a-f0-9]{64})$') { throw 'Failed to identify HEAD.' }
        $shallow = Invoke-NanoCommand git @('rev-parse','--is-shallow-repository') $RepositoryRoot
        if ($tagged -and $shallow -cne 'false') { throw 'Tagged builds require a full Git history.' }
        $count = [int](Invoke-NanoCommand git @('rev-list','--count','HEAD') $RepositoryRoot)
        if ($count -lt 1 -or $count -gt 65534) { throw "Invalid build number: $count" }
        $dirty = ![string]::IsNullOrWhiteSpace((Invoke-NanoCommand git @('status','--porcelain') $RepositoryRoot))
    }
    if ($tagged)
    {
        $current = (Invoke-NanoCommand git @('tag','--points-at','HEAD') $RepositoryRoot) -split '\r?\n'
        if ($Force)
        {
            $all = (Invoke-NanoCommand git @('tag','--list') $RepositoryRoot) -split '\r?\n'
            if ($current -cnotcontains $Tag -and $all -ccontains $Tag) { throw "Tag points to another commit: $Tag" }
        }
        else
        {
            $candidates = @($current | Where-Object {
                (Test-NanoTag $_) -and (!$Tag -or $_ -ceq $Tag) -and ($null -eq $Version -or $_.Split('/')[2] -ceq "$Version")
            })
            if ($candidates.Count -ne 1) { throw 'Expected one matching release tag on HEAD. Select it with -Tag.' }
            $Tag = $candidates[0]
        }
        $channel = $Tag.Split('/')[1]
        $numeric = [version]$Tag.Split('/')[2]
        if ($null -ne $Version -and $numeric -ne $Version) { throw '-Version must match the release tag.' }
        $sequence = $numeric.Revision
        $base = $numeric.ToString(3)
    }
    else
    {
        $props = [xml](Get-Content -LiteralPath "$RepositoryRoot/Directory.Build.props" -Raw)
        $base = $props.SelectSingleNode('/Project/PropertyGroup/NanoBaseVersion').InnerText
        if (!(Test-NanoTag "rel/stable/$base.0")) { throw 'Invalid NanoBaseVersion.' }
        $channel = 'development'
        $sequence = 0
    }
    $product = if ($channel -eq 'beta') { "$base-beta.$sequence" } elseif ($tagged) { $base } else { "$base-dev" }
    [pscustomobject]@{
        ProductVersion = $product
        BaseVersion = $base
        FileVersion = "$base.$count"
        AssemblyVersion = "$base.0"
        ReleaseTag = $Tag
        Channel = $channel
        ReleaseSequence = $sequence
        BuildNumber = $count
        GitSha = $sha
        GitDirty = $dirty
        IsTestPackage = [bool]($Force -or !$tagged)
    }
}
