#Requires -Version 7.2
#Requires -Modules @{ ModuleName = 'Pester'; RequiredVersion = '5.7.1' }

BeforeDiscovery {
    $repository = [IO.Path]::GetFullPath("$PSScriptRoot/../..")
    Import-Module "$repository/scripts/publish/NanoInstaller.Release.psm1" -Force
}

Describe 'Nano Installer local release orchestration' {
    BeforeEach {
        $root = Join-Path $TestDrive "含空格 Nano $ Test $([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Force "$root/assets", "$root/scripts/publish" | Out-Null
        foreach ($asset in 'NanoInstaller.ico','NanoInstaller.icns','makensis.exe')
        {
            Set-Content -LiteralPath "$root/assets/$asset" 'fixture'
        }
        Copy-Item "$PSScriptRoot/../../scripts/publish/*" "$root/scripts/publish/"
        Set-Content -LiteralPath "$root/Directory.Build.props" '<Project><PropertyGroup><NanoBaseVersion>1.0.0</NanoBaseVersion></PropertyGroup></Project>'
        InModuleScope NanoInstaller.Release -Parameters @{ Languages = "$PSScriptRoot/../../src/NanoInstaller.Studio/I18n/Languages" } {
            param($Languages)
            $script:languages = $Languages
            $script:platform = 'win-x64'
            $script:headTags = 'rel/beta/2.5.0.4'
            $script:allTags = ''
            $script:history = 'false'
            $script:count = '123'
            $script:sdk = '10.0.404'
            $script:version = '2.5.0-beta.4'
            $script:ready = $true
            $script:protocol = 2
            $script:fail = ''
            $script:calls = [Collections.Generic.List[string]]::new()
            Mock Get-NanoHostRid { $script:platform }
            Mock Invoke-NanoCommand {
                $line = "$([IO.Path]::GetFileName($File)) $($Arguments -join ' ')"
                $script:calls.Add($line)
                if ($script:fail -and $line.Contains($script:fail)) { throw "Injected failure: $script:fail" }
                switch -Wildcard ($line)
                {
                    'git rev-parse --is-shallow-repository' { return $script:history }
                    'git rev-parse HEAD' { return ('a' * 40) }
                    'git rev-list --count HEAD' { return $script:count }
                    'git tag --points-at HEAD' { return $script:headTags }
                    'git tag --list' { return $script:allTags }
                    'git status --porcelain*' { return '' }
                    'makensis.exe /VERSION' { return 'v3.11' }
                    'git --version' { return 'git version 2.45.0' }
                    'cmake -S *' { return 'Configured' }
                    'dotnet --version' { return $script:sdk }
                    'dotnet restore *' {
                        $artifacts = ($Arguments | Where-Object { $_ -like '-p:ArtifactsPath=*' }).Substring('-p:ArtifactsPath='.Length)
                        $project = Split-Path $Arguments[1] -Leaf
                        $obj = [IO.Directory]::CreateDirectory("$artifacts/obj/$project")
                        Set-Content -LiteralPath "$($obj.FullName)/project.assets.json" '{}'
                        return 'Restored'
                    }
                    'dotnet publish *' {
                        $target = $Arguments[[array]::IndexOf($Arguments,'-o') + 1]
                        $component = Split-Path $Arguments[1] -Leaf
                        $suffix = if ($script:platform -eq 'win-x64') { '.exe' } else { '' }
                        if ($component -eq 'NanoInstaller.Cli') { $component = 'nano-installer' }
                        [IO.Directory]::CreateDirectory($target) | Out-Null
                        Set-Content -LiteralPath "$target/$component$suffix" 'fixture'
                        if ($component -eq 'NanoInstaller.Studio')
                        {
                            Copy-Item -LiteralPath $script:languages -Destination "$target/i18n" -Recurse
                        }
                        if ($component -in 'NanoInstaller.Studio','nano-installer')
                        {
                            [IO.Directory]::CreateDirectory("$target/templates") | Out-Null
                            Set-Content -LiteralPath "$target/templates/Default.nsiw" 'fixture'
                        }
                        return ''
                    }
                    'nano-installer* --version --json*' {
                        return (@{ version = $script:version; protocol = $script:protocol; templateReady = $script:ready
                            layoutVersions = @(1,2); error = '' } | ConvertTo-Json -Compress)
                    }
                    'nano-installer* validate *' { return '' }
                    'makensis.exe /NOCD *' {
                        $config = ($Arguments | Where-Object { $_ -like '/DNANO_CONFIG=*' }).Substring(14)
                        $script:compiledConfig = Get-Content -LiteralPath $config -Raw
                        $script:compiledPayload = Get-Content -LiteralPath (Join-Path (Split-Path $config) 'payload.nsh') -Raw
                        $path = [regex]::Match($script:compiledConfig, '(?m)^!define NANO_OUTPUT "([^"]+)"').Groups[1].Value
                        Set-Content -LiteralPath $path 'mock setup'
                        return ''
                    }
                    'codesign *' { return '' }
                    'ln *' { return '' }
                    'hdiutil create *' { Set-Content -LiteralPath $Arguments[-1] 'mock disk image'; return '' }
                    'hdiutil verify *' { return '' }
                    default { throw "Unexpected external command: $line" }
                }
            }
        }

    }

    InModuleScope NanoInstaller.Release {
        It 'resolves a beta display version and separate Windows file version' {
            $version = Get-NanoVersion -RepositoryRoot $TestDrive -Release
            $version.ProductVersion | Should -BeExactly '2.5.0-beta.4'
            $version.FileVersion | Should -BeExactly '2.5.0.123'
            $version.AssemblyVersion | Should -BeExactly '2.5.0.0'
            $version.ReleaseSequence | Should -Be 4
            $version.IsTestPackage | Should -BeFalse
        }

        It 'rejects malformed or ineligible release identities before any build' {
            foreach ($tag in 'v1.0.0','rel/beta/1.0.0','rel/beta/1.0.0.01','rel/stable/65535.0.1.1')
            {
                { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Tag $tag -Force } | Should -Throw
            }
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Force } | Should -Throw
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Version 2.5.0.5 } | Should -Throw
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Version 2.5.0 } | Should -Throw
            $script:headTags = ''
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release } | Should -Throw
            $script:headTags = "rel/beta/2.5.0.4`nrel/stable/2.5.0.4"
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release } | Should -Throw
            $stable = Get-NanoVersion -RepositoryRoot $TestDrive -Release -Tag rel/stable/2.5.0.4 -Version 2.5.0.4
            $stable.ProductVersion | Should -Be '2.5.0'
            $script:allTags = 'rel/beta/2.6.1.3'
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Force -Tag rel/beta/2.6.1.3 } | Should -Throw
            $script:allTags = ''
            (Get-NanoVersion -RepositoryRoot $TestDrive -Release -Force -Tag rel/beta/2.6.1.3).IsTestPackage | Should -BeTrue
            $script:history = 'true'
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Force -Tag rel/beta/2.6.1.3 } | Should -Throw
            $script:history = 'false'
            $script:count = '65535'
            { Get-NanoVersion -RepositoryRoot $TestDrive -Release -Force -Tag rel/beta/2.6.1.3 } | Should -Throw
        }
    }

    It 'prepares a separate restore graph for Windows AOT and never restores on publish' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe" -NuGetSource local
            $restores = @($script:calls | Where-Object { $_ -like 'dotnet restore *' })
            $restores | Should -HaveCount 5
            $restores | Where-Object { $_ -like '*--source local*' } | Should -HaveCount 5
            $restores | Where-Object { $_ -like '*-p:PublishAot=true*' } | Should -HaveCount 3
            $restores | Where-Object { $_ -like '*NuGetAudit=false*' } | Should -BeNullOrEmpty
            $script:calls | Where-Object { $_ -like 'dotnet publish *' } | Should -BeNullOrEmpty
            $script:calls.Clear()
            $null = Invoke-NanoPublish -RepositoryRoot $Root -Tag rel/beta/2.5.0.4
            $publishes = @($script:calls | Where-Object { $_ -like 'dotnet publish *' })
            $publishes | Should -HaveCount 5
            $script:calls | Where-Object { $_ -like 'dotnet restore *' } | Should -BeNullOrEmpty
            foreach ($publish in $publishes)
            {
                $publish | Should -Match '--no-restore'
                $publish | Should -Not -Match '--source|NuGetAudit=false'
                $component = [regex]::Match($publish, 'NanoInstaller\.(Cli|Studio|Bootstrap|Uninstall|Setup) ').Groups[1].Value
                $flavor = if ($component -in 'Studio','Cli') { 'managed' } else { 'aot' }
                $restore = $restores | Where-Object { $_ -like "*NanoInstaller.$component *" }
                foreach ($call in $publish,$restore)
                {
                    $call.Replace('\','/') | Should -Match "-p:ArtifactsPath=.+/win-x64/Release/$flavor( |$)"
                    $call | Should -Match '-p:SelfContained=true'
                }
            }
        }
    }

    It 'refuses a missing or stale restore before publishing any component' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            { Invoke-NanoPublish -RepositoryRoot $Root } | Should -Throw '*install-dependency.ps1*'
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $script:sdk = '10.0.405'
            { Invoke-NanoPublish -RepositoryRoot $Root } | Should -Throw '*install-dependency.ps1*'
            $script:sdk = '10.0.404'
            { Invoke-NanoPublish -RepositoryRoot $Root -Configuration Debug } | Should -Throw '*install-dependency.ps1*'
            $assets = "$Root/artifacts/dependencies/win-x64/Release/aot/obj/NanoInstaller.Setup/project.assets.json"
            [IO.File]::Delete($assets)
            { Invoke-NanoPublish -RepositoryRoot $Root } | Should -Throw '*Setup*install-dependency.ps1*'
            Set-Content -LiteralPath $assets '{}'
            Set-Content -LiteralPath "$Root/Directory.Packages.props" '<Project />'
            { Invoke-NanoPublish -RepositoryRoot $Root } | Should -Throw '*install-dependency.ps1*'
            $script:calls | Where-Object { $_ -like 'dotnet publish *' } | Should -BeNullOrEmpty
        }
    }

    It 'directs custom sources to preparation and rejects cached components from another SDK' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            { Invoke-NanoPublish -RepositoryRoot $Root -NuGetSource local } | Should -Throw '*install-dependency.ps1*'
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $null = Invoke-NanoPublish -RepositoryRoot $Root -Tag rel/beta/2.5.0.4 -TemplatesOnly
            $script:sdk = '10.0.405'
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $script:calls.Clear()
            { Invoke-NanoPublish -RepositoryRoot $Root -Tag rel/beta/2.5.0.4 -TemplatesOnly -SkipBuild } | Should -Throw '*Mismatched*'
            $script:calls | Where-Object { $_ -like 'dotnet *' } | Should -BeNullOrEmpty
        }
    }

    It 'invalidates previously prepared dependencies when a new restore fails' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $script:fail = 'dotnet restore '
            { Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe" } | Should -Throw '*Injected failure*'
            { Invoke-NanoPublish -RepositoryRoot $Root } | Should -Throw '*install-dependency.ps1*'
        }
    }

    It 'assembles only through the mocked compiler and keeps a fresh, hashed Windows release' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $out = Invoke-NanoPublish -RepositoryRoot $Root -Release -NsisPath "$Root/assets/makensis.exe" -Jobs 3
            [IO.Path]::GetRelativePath($Root, $out).Replace('\','/') | Should -Match '^artifacts/releases/win-x64/\d{8}-\d{9}Z-[a-f0-9]{8}$'
            $manifest = Get-Content "$out/package-manifest.json" -Raw | ConvertFrom-Json
            $manifest.FileVersion | Should -Be '2.5.0.123'
            $manifest.ReleaseTag | Should -Be 'rel/beta/2.5.0.4'
            $manifest.IsTestPackage | Should -BeFalse
            $setup = "$out/NanoInstaller-2.5.0-beta.4-win-x64-setup.exe"
            $item = $manifest.Files | Where-Object Path -like '*-setup.exe'
            $item.Sha256 | Should -Be (Get-FileHash -LiteralPath $setup).Hash
            $script:compiledPayload | Should -Match 'NanoInstaller\.Studio\.exe'
            $script:compiledPayload | Should -Match 'nano-installer\.exe'
            $script:compiledConfig | Should -Match '2\.5\.0\.123'
            $configLines = $script:compiledConfig -split '\r?\n'
            $helper = [IO.Path]::Combine($Root, 'scripts', 'publish', 'NanoInstaller.Install.ps1')
            $icon = [IO.Path]::Combine($Root, 'assets', 'NanoInstaller.ico')
            $configLines | Should -Contain ('!define NANO_HELPER "' + $helper + '"')
            $configLines | Should -Contain ('!define NANO_ICON "' + $icon + '"')
            $compiled = [regex]::Match($script:compiledConfig, '(?m)^!define NANO_OUTPUT "([^"]+)"').Groups[1].Value
            $stage = [IO.Path]::GetDirectoryName($compiled)
            $configLines | Should -Contain ('!define NANO_PAYLOAD "' + [IO.Path]::Combine($stage, 'payload.nsh') + '"')
            $payloadLines = $script:compiledPayload -split '\r?\n'
            foreach ($path in $manifest.Files.Path | Where-Object { $_ -like 'NanoInstaller/*' })
            {
                $nativePath = [IO.Path]::Combine($stage, 'output', $path.Replace('/', [IO.Path]::DirectorySeparatorChar))
                $payloadLines | Should -Contain ('File "' + $nativePath + '"')
            }
            $script:compiledPayload | Should -Match 'template\.json'
            foreach ($id in 'en-US','zh-CN','ja-JP')
            {
                $manifest.Files.Path | Should -Contain "NanoInstaller/i18n/$id.json"
                $script:compiledPayload | Should -Match ('i18n[\\/]' + [regex]::Escape("$id.json"))
            }
            $script:calls | Where-Object { $_ -like 'dotnet publish *' } | Should -HaveCount 5
            $script:calls | Where-Object { $_ -like 'dotnet publish *' } | ForEach-Object {
                $_ | Should -Match '-p:Version=2\.5\.0-beta\.4'
                $_ | Should -Match '-p:AssemblyVersion=2\.5\.0\.0'
                $_ | Should -Match '-p:InformationalVersion=2\.5\.0-beta\.4'
                $_ | Should -Match '-p:FileVersion=2\.5\.0\.123'
                $_ | Should -Match '-m:3'
            }
            $script:calls.Clear()
            $retry = Invoke-NanoPublish -RepositoryRoot $Root -Release -NsisPath "$Root/assets/makensis.exe" -SkipBuild
            $retry | Should -Not -Be $out
            $script:calls | Where-Object { $_ -like 'dotnet publish *' } | Should -BeNullOrEmpty
            { Invoke-NanoPublish -RepositoryRoot $Root -Release -OutputDirectory $out -NsisPath "$Root/assets/makensis.exe" } | Should -Throw
            Test-Path -LiteralPath $setup | Should -BeTrue
        }
    }

    It 'does not leave an output tree on failure at <Stage>' -ForEach @(
        @{ Stage = 'publish ' }, @{ Stage = 'makensis.exe /NOCD' }, @{ Stage = '--version --json' }
    ) {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root; Stage = $Stage } {
            param($Root, $Stage)
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $script:fail = $Stage
            { Invoke-NanoPublish -RepositoryRoot $Root -Release -NsisPath "$Root/assets/makensis.exe" -OutputDirectory "$Root/release" } | Should -Throw '*Injected failure*'
            Test-Path -LiteralPath "$Root/release" | Should -BeFalse
            Get-ChildItem -LiteralPath $Root -Force -Filter '.nano-*' | Should -BeNullOrEmpty
        }
    }

    It 'rejects unsupported hosts and incompatible inputs before publishing' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            $Root | Should -Not -BeNullOrEmpty
            $script:platform = 'linux-x64'
            { Invoke-NanoPublish -RepositoryRoot $Root -Release } | Should -Throw
            $script:platform = 'osx-x64'
            { Invoke-NanoPublish -RepositoryRoot $Root -Release -RuntimeIdentifier win-x64 } | Should -Throw
            { Invoke-NanoPublish -RepositoryRoot $Root -Release } | Should -Throw
            { Invoke-NanoPublish -RepositoryRoot $Root -TemplatesOnly } | Should -Throw
            $script:platform = 'win-x64'
            { Invoke-NanoPublish -RepositoryRoot $Root -Preview } | Should -Throw
            { Invoke-NanoPublish -RepositoryRoot $Root -Release -NsisPath "$Root/not-found" } | Should -Throw
            { Invoke-NanoPublish -RepositoryRoot $Root -SkipBuild } | Should -Throw
            $script:calls | Where-Object { $_ -like 'dotnet publish *' } | Should -BeNullOrEmpty
        }
    }

    It 'produces protocol 2 metadata using the development base version and no Studio' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            $script:version = '1.0.0-dev'
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $script:calls.Clear()
            $out = Invoke-NanoPublish -RepositoryRoot $Root -TemplatesOnly -OutputDirectory "$Root/transfer"
            $template = Get-Content "$out/win-x64/template.json" -Raw | ConvertFrom-Json
            $template.protocol | Should -Be 2
            $template.capabilities | Should -Contain 'expressions'
            $template.capabilities | Should -Contain 'uninstallActions'
            $template.capabilities | Should -Contain 'windowsIntegration'
            $template.capabilities | Should -Contain 'licenseFiles'
            $template.capabilities | Should -Contain 'environmentVariables'
            $template.capabilities | Should -Contain 'urlProtocols'
            $template.capabilities | Should -Contain 'prerequisites'
            $template.version | Should -Be '1.0.0-dev'
            $template.files.'Bootstrap.exe' | Should -Be (Get-FileHash "$out/win-x64/Bootstrap.exe").Hash
            $script:calls | Where-Object { $_ -like '*NanoInstaller.Studio*' } | Should -BeNullOrEmpty
        }
    }

    It 'publishes a standalone macOS preview without Windows templates' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            $script:version = '1.0.0-dev'
            $script:platform = 'osx-arm64'
            $script:ready = $false
            Invoke-NanoDependencyInstall -RepositoryRoot $Root
            $script:calls | Where-Object { $_ -like 'dotnet restore *' } | Should -HaveCount 2
            $out = Invoke-NanoPublish -RepositoryRoot $Root -Preview -OutputDirectory "$Root/preview"
            Test-Path "$out/NanoInstaller-1.0.0-dev-osx-arm64-preview.dmg" | Should -BeTrue
            $manifest = Get-Content "$out/package-manifest.json" -Raw | ConvertFrom-Json
            foreach ($id in 'en-US','zh-CN','ja-JP')
            {
                $manifest.Files.Path | Should -Contain "Nano Installer Studio.app/Contents/MacOS/i18n/$id.json"
            }
            $script:calls | Where-Object { $_ -like '*Bootstrap*' } | Should -BeNullOrEmpty
            $script:calls | Where-Object { $_ -like 'hdiutil verify*' } | Should -HaveCount 1
        }
    }

    It 'rejects an invalid translation before signing or packaging' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            Copy-Item -LiteralPath $script:languages -Destination "$Root/Languages" -Recurse
            $script:languages = "$Root/Languages"
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $pack = "$Root/Languages/ja-JP.json"
            $json = [IO.File]::ReadAllText($pack).Replace('{1}', '{0}')
            [IO.File]::WriteAllText($pack, $json)
            { Invoke-NanoPublish -RepositoryRoot $Root -Release -NsisPath "$Root/assets/makensis.exe" } |
                Should -Throw '*mismatched format arguments*'
            $script:calls | Where-Object { $_ -like 'makensis.exe /NOCD*' } | Should -BeNullOrEmpty
        }
    }

    It 'rejects an incompatible CLI protocol' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            $script:version = '1.0.0-dev'
            $Root | Should -Not -BeNullOrEmpty
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $script:protocol = 1
            { Invoke-NanoPublish -RepositoryRoot $Root -TemplatesOnly } | Should -Throw '*protocol*'
        }
    }

    It 'transfers a matching template into a release DMG and preserves native version fields' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -NsisPath "$Root/assets/makensis.exe"
            $transfer = Invoke-NanoPublish -RepositoryRoot $Root -TemplatesOnly -Tag rel/beta/2.5.0.4
            $script:platform = 'osx-x64'
            Invoke-NanoDependencyInstall -RepositoryRoot $Root
            $script:calls.Clear()
            $out = Invoke-NanoPublish -RepositoryRoot $Root -Release -Templates "$transfer/win-x64" -SigningIdentity 'Test identity'
            $plist = Get-Content "$out/Nano Installer Studio.app/Contents/Info.plist" -Raw
            $plist | Should -Match '<key>CFBundleVersion</key><string>123</string>'
            $plist | Should -Match '<key>CFBundleShortVersionString</key><string>2\.5\.0</string>'
            Test-Path "$out/NanoInstaller-2.5.0-beta.4-osx-x64.dmg" | Should -BeTrue
            Test-Path "$out/Nano Installer Studio.app/Contents/MacOS/templates/win-x64/template.json" | Should -BeTrue
            $script:calls | Where-Object { $_ -like 'codesign *Test identity*' } | Should -HaveCount 2
            $script:calls | Where-Object { $_ -like '*Bootstrap*' } | Should -BeNullOrEmpty
        }
    }

    It 'keeps portable Windows publishing independent of NSIS and detects stale cache files' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            $script:version = '1.0.0-dev'
            Invoke-NanoDependencyInstall -RepositoryRoot $Root -Configuration Debug -NsisPath "$Root/assets/makensis.exe"
            $script:calls.Clear()
            $out = Invoke-NanoPublish -RepositoryRoot $Root -Configuration Debug
            Test-Path "$out/NanoInstaller/cli/nano-installer.exe" | Should -BeTrue
            $script:calls | Where-Object { $_ -like 'makensis*' } | Should -BeNullOrEmpty
            $script:calls | Where-Object { $_ -like 'dotnet publish *--no-restore*' } | Should -HaveCount 5
            $cache = "$Root/artifacts/publish-cache/win-x64/Debug/Cli/files/nano-installer.exe"
            Set-Content -LiteralPath $cache 'damaged'
            { Invoke-NanoPublish -RepositoryRoot $Root -SkipBuild -Configuration Debug } | Should -Throw '*Corrupted*'
        }
    }

    It 'refuses a failed macOS verification and cleans the staging directory' {
        InModuleScope NanoInstaller.Release -Parameters @{ Root = $root } {
            param($Root)
            $script:version = '1.0.0-dev'
            $script:platform = 'osx-arm64'
            $script:ready = $false
            Invoke-NanoDependencyInstall -RepositoryRoot $Root
            $script:fail = 'hdiutil verify'
            { Invoke-NanoPublish -RepositoryRoot $Root -Preview -OutputDirectory "$Root/invalid" } | Should -Throw '*Injected failure*'
            Test-Path -LiteralPath "$Root/invalid" | Should -BeFalse
            Get-ChildItem -LiteralPath $Root -Force -Filter '.nano-*' | Should -BeNullOrEmpty
        }
    }

    It 'checks conservative NSIS literal boundaries' {
        InModuleScope NanoInstaller.Release {
            ConvertTo-NanoLiteral 'A $x' | Should -BeExactly 'A $$x'
            ConvertTo-NanoLiteral 'A $x' -CompileTime | Should -BeExactly 'A $x'
            foreach ($value in @('${variable}','$%ENV%',"line`nbreak",'quote"'))
            {
                { ConvertTo-NanoLiteral $value } | Should -Throw
            }
        }
    }

    It 'binds --force on the release entry point and preserves the publish alias' {
        $releaseScript = Get-Command "$PSScriptRoot/../../release.ps1"
        $releaseScript.Parameters['Force'].Aliases | Should -Contain '-force'
        $publishScript = Get-Command "$PSScriptRoot/../../publish.ps1"
        $publishScript.Parameters['OutputDirectory'].Aliases | Should -Contain 'Output'
        foreach ($option in 'TemplatesOnly','Preview','CreateInstaller','CreateDmg')
        {
            $publishScript.Parameters.ContainsKey($option) | Should -BeTrue
        }
    }
}
