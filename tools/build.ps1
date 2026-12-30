# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

param([switch]$Test, [switch]$RootCopy)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    . "$PSScriptRoot\icon.ps1"
    $icon = Join-Path ([IO.Path]::GetTempPath()) ("Pacer-" + [guid]::NewGuid() + ".ico")
    New-PacerIcon $icon
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $meta = Join-Path $env:WINDIR 'System32\WinMetadata'
    $refs = @("System.Web.Extensions.dll", "System.Xaml.dll", "System.Drawing.dll",
        "System.Windows.Forms.dll", "System.Runtime.dll", "System.Runtime.WindowsRuntime.dll",
        "WPF\WindowsBase.dll", "WPF\PresentationCore.dll", "WPF\PresentationFramework.dll",
        "WPF\WindowsFormsIntegration.dll", "WPF\UIAutomationTypes.dll", "WPF\UIAutomationProvider.dll") |
        ForEach-Object { "/r:$fx\$_" }
    $refs += @("/r:$meta\Windows.UI.winmd", "/r:$meta\Windows.Foundation.winmd")
    $options = @("/win32icon:$icon",'/nologo','/optimize+','/warnaserror+','/win32manifest:src\Windows.manifest',
        '/resource:src\Dashboard.xaml,Dashboard.xaml', '/resource:src\Themes.xaml,Themes.xaml',
        '/resource:src\Controls.xaml,Controls.xaml', '/resource:src\AllowanceDialog.xaml,AllowanceDialog.xaml',
        '/resource:src\ResetDialog.xaml,ResetDialog.xaml',
        '/resource:src\ThemeManager.xaml,ThemeManager.xaml', '/resource:src\LicenseDialog.xaml,LicenseDialog.xaml',
        '/resource:LICENSE,LICENSE')
    if ($Test) {
        $file = Join-Path ([IO.Path]::GetTempPath()) ("PacerChecks-" + [guid]::NewGuid() + ".exe")
        try {
            & "$fx\csc.exe" @refs @options /define:TEST /target:exe /main:Pacer.Checks "/out:$file" 'src\*.cs' 'tests\*.cs'
            if ($LASTEXITCODE) { throw "Test build failed." }
            & $file
            if ($LASTEXITCODE) { throw "Checks failed." }
        } finally {
            if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
        }
    } else {
        $output = Join-Path (Get-Location) 'dist\windows\JAM Codex Pacer'
        if ((Test-Path -LiteralPath $output) -and
            (Get-ChildItem -LiteralPath $output -Force -Name | Where-Object { $_ -eq 'app' -and $_ -cne 'app' })) {
            throw 'Move the legacy output aside before rebuilding into a fresh directory.'
        }
        $manual = Join-Path $output 'app'
        $images = Join-Path $manual 'docs\screenshots'
        [IO.Directory]::CreateDirectory($images) | Out-Null
        $exe = Join-Path $output 'JAM Codex Pacer.exe'
        $newBuild = !(Test-Path -LiteralPath $exe)
        & "$fx\csc.exe" @refs @options /target:winexe "/out:$exe" 'src\*.cs'
        if ($LASTEXITCODE) { throw "Build failed." }
        # Adapt the published manual for the new portable layout.
        $guide = [IO.File]::ReadAllText((Resolve-Path 'README.md').Path).Replace('**App**', '**app**').Replace('**App/', '**app/')
        # Git archive expands the commit ID only for a committed snapshot.
        $source = (Get-Content -Raw -LiteralPath 'tools\source-url.txt').Trim()
        if ($source -cmatch '/[0-9a-f]{40}\.zip$') {
            $guide += "`n[Download the source code for this build]($source)`n"
        }
        $assets = Join-Path $manual 'assets'
        [IO.Directory]::CreateDirectory($assets) | Out-Null
        # Rebuilding a local installation must preserve edits and intentional absence.
        $themes = Join-Path $assets 'JAM Themes.json'
        if ($newBuild -and !(Test-Path -LiteralPath $themes)) {
            [IO.File]::Copy((Resolve-Path 'assets\JAM Themes.json').Path, $themes)
        }
        Copy-Item -LiteralPath 'LICENSE' -Destination $manual -Force
        [IO.File]::WriteAllText((Join-Path $manual 'README.md'), $guide)
        $paths = [regex]::Matches((Get-Content -Raw -LiteralPath 'README.md'), 'docs/screenshots/[A-Za-z0-9_-]+\.png')
        if (!$paths.Count) { throw "No manual screenshots found." }
        foreach ($path in $paths) {
            Copy-Item -LiteralPath $path.Value -Destination $images -Force
        }
        if ($RootCopy) {
            [IO.Directory]::CreateDirectory((Join-Path (Get-Location) 'app\assets')) | Out-Null
            $rootThemes = Join-Path (Get-Location) 'app\assets\JAM Themes.json'
            if (!(Test-Path -LiteralPath '.\JAM Codex Pacer.exe') -and !(Test-Path -LiteralPath $rootThemes)) {
                [IO.File]::Copy((Resolve-Path 'assets\JAM Themes.json').Path, $rootThemes)
            }
            Copy-Item -LiteralPath $exe -Destination '.\JAM Codex Pacer.exe' -Force
        }
        Write-Output $exe
    }
} finally {
    if ($icon -and (Test-Path -LiteralPath $icon)) { Remove-Item -LiteralPath $icon }
    Pop-Location
}
