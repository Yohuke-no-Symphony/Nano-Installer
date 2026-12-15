#Requires -Version 7.2

function Get-NanoNsisCompiler([string] $Root, [string] $NsisPath, [switch] $Optional)
{
    $candidates = if ($NsisPath) { $NsisPath } else {
        $command = Get-Command makensis.exe -CommandType Application -ErrorAction SilentlyContinue
        if ($command) { $command.Source }
        foreach ($directory in @("${env:ProgramFiles(x86)}", "$env:ProgramFiles"))
        {
            if ($directory) { "$directory/NSIS/makensis.exe" }
        }
    }
    foreach ($candidate in $candidates)
    {
        if (!(Test-Path -LiteralPath $candidate -PathType Leaf)) { continue }
        $compiler = (Resolve-Path -LiteralPath $candidate).ProviderPath
        $result = Invoke-NanoCommand $compiler @('/VERSION') $Root
        if ($result -match '^v?(\d+\.\d+(?:\.\d+)?)$' -and [version]$Matches[1] -ge [version]'3.11')
        {
            return [pscustomobject]@{ Path = $compiler; Version = $Matches[1] }
        }
        if ($NsisPath) { throw "Expected NSIS 3.11 or newer. Found '$result'." }
    }
    if ($Optional)
    {
        Write-Warning 'Install NSIS 3.11+ or specify -NsisPath to create Windows installers. Portable builds and templates can proceed.'
        return
    }
    throw 'Install NSIS 3.11 or newer on the Windows build host or specify -NsisPath.'
}

function ConvertTo-NanoLiteral([string] $Value, [switch] $CompileTime)
{
    if ($Value -match '[\x00-\x1f"]' -or $Value.Contains('${') -or $Value.Contains('$%'))
    {
        throw 'Unsupported control character, quote, or NSIS preprocessor reference in path.'
    }
    if ($CompileTime) { return $Value }
    return $Value.Replace('$','$$')
}

function New-NanoInstaller
{
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'Low')]
    param($Context, [string] $Studio, [string] $Output, [string] $Stage, $Compiler)
    if (!$PSCmdlet.ShouldProcess($Output, 'Build the Windows installer with NSIS')) { throw 'Packaging cancelled.' }
    $root = $Context.Root
    $identity = $Context.Identity
    $name = "NanoInstaller-$($identity.ProductVersion)-win-x64-setup.exe"
    $compiled = Join-Path $Stage $name
    $include = Join-Path $Stage 'payload.nsh'
    $config = Join-Path $Stage 'configuration.nsh'
    $scripts = Join-Path $root 'scripts' 'publish'
    $source = Join-Path $scripts 'NanoInstaller.nsi'
    $helper = Join-Path $scripts 'NanoInstaller.Install.ps1'
    $icon = Join-Path $root 'assets' 'NanoInstaller.ico'
    foreach ($path in $source,$helper,$icon) { Assert-NanoFile $path }
    $entries = @(Get-NanoInventory $Studio)
    $lines = [Collections.Generic.List[string]]::new()
    $previous = $null
    foreach ($entry in $entries)
    {
        if ($entry.Path.Split('/')[0] -in 'Uninstall.exe','.nano-suite.json','.nano-install.json','install-state.ini')
        {
            throw "Reserved installation path: $($entry.Path)"
        }
        $directory = [IO.Path]::GetDirectoryName($entry.Path).Replace('/','\')
        if ($directory -cne $previous)
        {
            $relative = if ($directory) { '\' + (ConvertTo-NanoLiteral $directory) } else { '' }
            $lines.Add('SetOutPath "$PLUGINSDIR\payload' + $relative + '"')
            $previous = $directory
        }
        $inputPath = ConvertTo-NanoLiteral ([IO.Path]::GetFullPath($entry.Path, $Studio)) -CompileTime
        $lines.Add('File "' + $inputPath + '"')
    }
    [IO.File]::WriteAllLines($include, $lines, [Text.UTF8Encoding]::new($false))
    $definitions = [ordered]@{
        NANO_PRODUCT_VERSION = $identity.ProductVersion
        NANO_FILE_VERSION = $identity.FileVersion
        NANO_OUTPUT = $compiled
        NANO_ICON = $icon
        NANO_PAYLOAD = $include
        NANO_HELPER = $helper
        NANO_SIZE = [math]::Ceiling(($entries | Measure-Object Bytes -Sum).Sum / 1024)
    }
    $values = foreach ($pair in $definitions.GetEnumerator())
    {
        '!define ' + $pair.Key + ' "' + (ConvertTo-NanoLiteral ([string]$pair.Value) -CompileTime) + '"'
    }
    [IO.File]::WriteAllLines($config, [string[]]$values, [Text.UTF8Encoding]::new($false))
    $null = Invoke-NanoCommand $Compiler.Path @('/NOCD','/WX','/V3','/INPUTCHARSET','UTF8',"/DNANO_CONFIG=$config",$source) $root
    Assert-NanoFile $compiled
    [IO.File]::Move($compiled, (Join-Path $Output $name))
}

function Set-NanoAppBundle
{
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'Low')]
    param($Context, [string] $Studio, [string] $SigningIdentity)
    if (!$PSCmdlet.ShouldProcess($Studio, 'Create and sign the macOS app bundle')) { throw 'Packaging cancelled.' }
    $root = $Context.Root
    $contents = Split-Path $Studio
    $app = Split-Path $contents
    $resources = [IO.Directory]::CreateDirectory("$contents/Resources").FullName
    Copy-Item -LiteralPath "$root/assets/NanoInstaller.icns" -Destination $resources
    $base = $Context.Identity.BaseVersion
    $number = $Context.Identity.BuildNumber
    @"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Nano Installer Studio</string>
<key>CFBundleIdentifier</key><string>com.yosymph.nano-installer</string>
<key>CFBundleExecutable</key><string>NanoInstaller.Studio</string>
<key>CFBundleIconFile</key><string>NanoInstaller.icns</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleVersion</key><string>$number</string>
<key>CFBundleShortVersionString</key><string>$base</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
"@ | Set-Content -LiteralPath "$contents/Info.plist" -Encoding utf8NoBOM
    $null = Invoke-NanoCommand /usr/bin/codesign @('--force','--sign',$SigningIdentity,"$Studio/nano-installer") $root
    $null = Invoke-NanoCommand /usr/bin/codesign @('--force','--deep','--sign',$SigningIdentity,$app) $root
    $null = Invoke-NanoCommand /usr/bin/codesign @('--verify','--deep','--strict',$app) $root
}

function New-NanoDiskImage
{
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'Low')]
    param($Context, [string] $Output, [string] $Stage, [switch] $Preview)
    if (!$PSCmdlet.ShouldProcess($Output, 'Build the disk image')) { throw 'Packaging cancelled.' }
    $suffix = if ($Preview) { '-preview' } else { '' }
    $name = "NanoInstaller-$($Context.Identity.ProductVersion)-$($Context.Rid)$suffix.dmg"
    $dmg = Join-Path $Stage $name
    $image = [IO.Directory]::CreateDirectory("$Stage/image").FullName
    $app = "$image/Nano Installer Studio.app"
    [IO.Directory]::Move("$Output/Nano Installer Studio.app", $app)
    try
    {
        $null = Invoke-NanoCommand /bin/ln @('-s','/Applications',"$image/Applications") $Context.Root
        $null = Invoke-NanoCommand /usr/bin/hdiutil @('create','-volname','Nano Installer','-fs','HFS+','-format','UDZO','-srcfolder',$image,$dmg) $Context.Root
        Assert-NanoFile $dmg
        $null = Invoke-NanoCommand /usr/bin/hdiutil @('verify',$dmg) $Context.Root
        [IO.File]::Move($dmg, (Join-Path $Output $name))
    }
    finally { [IO.Directory]::Move($app, "$Output/Nano Installer Studio.app") }
}
