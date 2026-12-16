# Validate an isolated build without starting a live usage reader.
param([string]$Directory)
$ErrorActionPreference = 'Stop'
if (!$Directory) { $Directory = Join-Path (Split-Path $PSScriptRoot) 'dist\windows\JAM Codex Pacer' }
$exe = Join-Path $Directory 'JAM Codex Pacer.exe'
$manual = Join-Path $Directory 'app\README.md'
if (@(Get-ChildItem -LiteralPath $Directory -Force).Count -ne 2) { throw 'Unexpected portable root layout.' }
if ((Get-ChildItem -LiteralPath $Directory -Force -Name) -cnotcontains 'app') { throw 'Expected lowercase app folder.' }
if (!(Get-Content -Raw -LiteralPath $manual).Contains('app/README.md')) { throw 'Incorrect manual path.' }
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $exe).Path))
$resources = $assembly.GetManifestResourceNames()
foreach ($resource in 'Dashboard.xaml','Controls.xaml','Themes.xaml','AllowanceDialog.xaml','modern-color-schemes.json') {
    if ($resources -cnotcontains $resource) { throw "Missing embedded resource: $resource" }
}
$stream = $assembly.GetManifestResourceStream('modern-color-schemes.json')
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $digest = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLowerInvariant()
    if ($digest -cne (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'catalog.sha256') -Raw).Trim()) {
        throw 'The final Windows executable contains an unapproved theme catalog. Check export and line endings.'
    }
} finally { $sha.Dispose(); $stream.Dispose() }
$images = [regex]::Matches((Get-Content -Raw -LiteralPath $manual), 'docs/screenshots/[A-Za-z0-9_-]+\.png')
if (!$images.Count) { throw 'No screenshots referenced.' }
foreach ($image in $images) {
    if (!(Test-Path -LiteralPath (Join-Path (Split-Path $manual) $image.Value) -PathType Leaf)) {
        throw "Missing screenshot: $image"
    }
}
Write-Output 'Windows portable layout, embedded resources and offline manual passed.'
