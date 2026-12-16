param([switch]$Test, [switch]$RootCopy)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    if ((Get-Content -Raw -LiteralPath 'src/modern-color-schemes.json').Contains("`r`n")) {
        throw 'Catalog line endings changed. Restore the reviewed export or prepare the archive with git -c core.autocrlf=false archive.'
    }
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
        '/resource:src\Controls.xaml,Controls.xaml',
        '/resource:src\modern-color-schemes.json,modern-color-schemes.json')
    if ($Test) {
        $file = Join-Path ([IO.Path]::GetTempPath()) ("PacerChecks-" + [guid]::NewGuid() + ".exe")
        try {
            & "$fx\csc.exe" @refs @options /target:exe /main:Pacer.Checks "/out:$file" 'src\*.cs' 'tests\*.cs'
            if ($LASTEXITCODE) { throw "Test build failed." }
            & $file
            if ($LASTEXITCODE) { throw "Checks failed." }
        } finally {
            if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
        }
    } else {
        $output = Join-Path (Get-Location) 'dist\windows\JAM Codex Pacer'
        $manual = Join-Path $output 'App'
        $images = Join-Path $manual 'docs\screenshots'
        [IO.Directory]::CreateDirectory($images) | Out-Null
        $exe = Join-Path $output 'JAM Codex Pacer.exe'
        & "$fx\csc.exe" @refs @options /target:winexe "/out:$exe" 'src\*.cs'
        if ($LASTEXITCODE) { throw "Build failed." }
        Copy-Item -LiteralPath 'README.md' -Destination $manual -Force
        $paths = [regex]::Matches((Get-Content -Raw -LiteralPath 'README.md'), 'docs/screenshots/[A-Za-z0-9_-]+\.png')
        if (!$paths.Count) { throw "No manual screenshots found." }
        foreach ($path in $paths) {
            Copy-Item -LiteralPath $path.Value -Destination $images -Force
        }
        if ($RootCopy) { Copy-Item -LiteralPath $exe -Destination '.\JAM Codex Pacer.exe' -Force }
        Write-Output $exe
    }
} finally {
    if ($icon -and (Test-Path -LiteralPath $icon)) { Remove-Item -LiteralPath $icon }
    Pop-Location
}
