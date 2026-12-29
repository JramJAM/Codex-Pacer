# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

# Validate an isolated build without starting a live usage reader.
param([string]$Directory)
$ErrorActionPreference = 'Stop'
if (!$Directory) { $Directory = Join-Path (Split-Path $PSScriptRoot) 'dist\windows\JAM Codex Pacer' }
$exe = Join-Path $Directory 'JAM Codex Pacer.exe'
$manual = Join-Path $Directory 'app\README.md'
if (@(Get-ChildItem -LiteralPath $Directory -Force).Count -ne 2) { throw 'Unexpected portable root layout.' }
if ((Get-ChildItem -LiteralPath $Directory -Force -Name) -cnotcontains 'app') { throw 'Expected lowercase app folder.' }
$guide = Get-Content -Raw -LiteralPath $manual
if (!$guide.Contains('app/README.md')) { throw 'Incorrect manual path.' }
$repo = Split-Path $PSScriptRoot
$defaults = Join-Path $Directory 'app\assets\JAM Themes.json'
if ((Get-FileHash -LiteralPath $defaults).Hash -ne (Get-FileHash -LiteralPath (Join-Path $repo 'assets\JAM Themes.json')).Hash) {
    throw 'Incorrect default theme collection.'
}
$license = Join-Path $Directory 'app\LICENSE'
$expected = (Get-FileHash -LiteralPath (Join-Path $repo 'LICENSE')).Hash
if ((Get-FileHash -LiteralPath $license).Hash -ne $expected -or !$guide.Contains('[MIT License with Commons Clause v1.0](LICENSE)') -or
    !$guide.Contains('source-available')) { throw 'Missing or changed portable license.' }
$source = (Get-Content -Raw -LiteralPath (Join-Path $repo 'tools\source-url.txt')).Trim()
if ($guide.Contains('$Format:') -or ($source -match '/[0-9a-f]{40}\.zip$' -and !$guide.Contains($source))) {
    throw 'Invalid source archive link.'
}
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $exe).Path))
$embedded = $assembly.GetManifestResourceStream('LICENSE')
try {
    if (!$embedded -or (Get-FileHash -InputStream $embedded).Hash -ne $expected) { throw 'Invalid embedded license.' }
} finally { if ($embedded) { $embedded.Dispose() } }
$metadata = $assembly.GetCustomAttributes([Reflection.AssemblyMetadataAttribute], $false)
if (!($metadata | Where-Object { $_.Key -eq 'License' -and $_.Value -eq 'MIT + Commons Clause' })) {
    throw 'Missing Windows license metadata.'
}
$resources = $assembly.GetManifestResourceNames()
foreach ($resource in 'Dashboard.xaml','Controls.xaml','Themes.xaml','AllowanceDialog.xaml','ResetDialog.xaml','ThemeManager.xaml','LicenseDialog.xaml') {
    if ($resources -cnotcontains $resource) { throw "Missing embedded resource: $resource" }
}
if ($resources -like '*.json') { throw 'Unexpected bundled JSON in the Windows executable.' }
$images = [regex]::Matches($guide, 'docs/screenshots/[A-Za-z0-9_-]+\.png')
if (!$images.Count) { throw 'No screenshots referenced.' }
foreach ($image in $images) {
    if (!(Test-Path -LiteralPath (Join-Path (Split-Path $manual) $image.Value) -PathType Leaf)) {
        throw "Missing screenshot: $image"
    }
}
Write-Output 'Windows portable layout, embedded resources and offline manual passed.'
