#Requires -Version 7.2
#Requires -Modules @{ ModuleName = 'Pester'; RequiredVersion = '5.7.1' }

BeforeAll {
    $repository = [IO.Path]::GetFullPath("$PSScriptRoot/../..")
    . "$repository/scripts/publish/NanoInstaller.Install.ps1"
}

Describe 'NSIS ownership decisions on isolated fixtures' {
    It 'retains a pre-existing, case-insensitive CLI directory without claiming it' {
        $path = ';%USERPROFILE%\bin;"C:\Tools\Cli\";C:\Program Files\A'
        $plan = Get-SuitePathChange $path 'c:\tools\cli' $true $false
        $plan.Value | Should -BeExactly $path
        $plan.Owned | Should -BeFalse
    }

    It 'round trips long, unexpanded PATH values and only removes an owned segment' {
        $path = ('%LOCALAPPDATA%\A;' * 150) + 'C:\Other'
        $cli = 'C:\Nano Installer\cli'
        $plan = Get-SuitePathChange $path $cli $true $false
        $plan.Value | Should -BeExactly "$path;$cli"
        $plan.Owned | Should -BeTrue
        (Get-SuitePathChange "$path;$cli" $cli $false $false).Value | Should -BeExactly "$path;$cli"
        (Get-SuitePathChange "$path;$cli" $cli $false $true).Value | Should -BeExactly $path
    }

    It 'preserves changed files during removal and rejects replacing them during upgrade' {
        $path = Join-Path $TestDrive 'modified.lnk'
        Set-Content -LiteralPath $path 'original'
        $hash = (Get-FileHash $path).Hash
        (Test-SuiteOwnership $path $hash $true) | Should -BeTrue
        Set-Content -LiteralPath $path 'user-modified'
        (Test-SuiteOwnership $path $hash $false) | Should -BeFalse
        { Test-SuiteOwnership $path $hash $true } | Should -Throw
        { Test-SuiteOwnership $path '' $true } | Should -Throw
        Get-Content -LiteralPath $path | Should -Be 'user-modified'
    }

    It 'rejects traversal and reserved metadata paths from the previous manifest' {
        foreach ($name in '../outside','/rooted','C:\other','other:stream','a/../b','a//b','.nano-suite.json')
        {
            { Resolve-SuitePath $TestDrive $name } | Should -Throw
        }
        Resolve-SuitePath $TestDrive 'cli/nano-installer.exe' | Should -Be (Join-Path $TestDrive 'cli/nano-installer.exe')
    }

    It 'does not execute an uninstaller or helper from a user-controlled installation tree' {
        $nsis = Get-Content "$repository/scripts/publish/NanoInstaller.nsi" -Raw
        $nsis | Should -Match 'RequestExecutionLevel user'
        $nsis | Should -Match 'SetOutPath "\$PLUGINSDIR"'
        $nsis | Should -Match '-File "\$PLUGINSDIR\\NanoInstaller\.Install\.ps1"'
        $nsis | Should -Not -Match '(?i)RMDir /r|ExecWait .*\$INSTDIR|Set-ExecutionPolicy'
        $nsis | Should -Match 'MUI_LANGUAGE "Japanese"'
        $nsis | Should -Match 'MUI_LANGUAGE "SimpChinese"'
        $nsis | Should -Match 'MUI_LANGUAGE "English"'
    }
}
