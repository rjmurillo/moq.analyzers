BeforeAll {
    $script:Scanner = Join-Path -Path $PSScriptRoot -ChildPath '..' -AdditionalChildPath '..', 'todo-scanner', 'Scan-TodoComments.ps1'

    function Invoke-Scanner {
        param(
            [string]$Name,
            [string]$Content
        )

        $repo = Join-Path $TestDrive ([guid]::NewGuid())
        $file = Join-Path $repo $Name
        New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null
        git -C $repo init --quiet
        Set-Content -LiteralPath $file -Value $Content
        git -C $repo add -A

        & pwsh -NoProfile -NonInteractive -File $script:Scanner -Path $repo -FailOnUnlinked *> $null
        $LASTEXITCODE
    }
}

Describe 'Scan-TodoComments' {
    It 'fails on an unlinked marker' {
        Invoke-Scanner -Name 'src/A.cs' -Content '// TODO: fix' | Should -Be 1
    }

    It 'passes on a linked marker' {
        Invoke-Scanner -Name 'src/A.cs' -Content '// TODO(#123): fix' | Should -Be 0
    }

    It 'ignores the name of the scanner' {
        Invoke-Scanner -Name 'docs/a.md' -Content 'Run build/scripts/todo-scanner/Scan-TodoComments.ps1' | Should -Be 0
    }

    It 'still finds a marker next to the name of the scanner' {
        Invoke-Scanner -Name 'docs/a.md' -Content 'todo-scanner TODO: fix' | Should -Be 1
    }

    It 'ignores agent skills' {
        Invoke-Scanner -Name '.agents/skills/a/SKILL.md' -Content 'Every TODO needs an issue' | Should -Be 0
    }
}
