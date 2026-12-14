param([switch]$Test)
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
    $options = @("/win32icon:$icon",'/nologo','/optimize+','/warnaserror+','/win32manifest:App\Windows.manifest',
        '/resource:App\Dashboard.xaml,Dashboard.xaml', '/resource:App\Themes.xaml,Themes.xaml',
        '/resource:App\Controls.xaml,Controls.xaml',
        '/resource:App\modern-color-schemes.json,modern-color-schemes.json')
    if ($Test) {
        $file = Join-Path ([IO.Path]::GetTempPath()) ("PacerChecks-" + [guid]::NewGuid() + ".exe")
        try {
            & "$fx\csc.exe" @refs @options /target:exe /main:Pacer.Checks "/out:$file" 'App\*.cs' 'tests\*.cs'
            if ($LASTEXITCODE) { throw "Test build failed." }
            & $file
            if ($LASTEXITCODE) { throw "Checks failed." }
        } finally {
            if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
        }
    } else {
        & "$fx\csc.exe" @refs @options /target:winexe '/out:JAM Codex Pacer.exe' 'App\*.cs'
        if ($LASTEXITCODE) { throw "Build failed." }
    }
} finally {
    if ($icon -and (Test-Path -LiteralPath $icon)) { Remove-Item -LiteralPath $icon }
    Pop-Location
}
