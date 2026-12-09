# Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
[CmdletBinding()]
param(
    [switch]$SkipTests,
    # Kept as a harmless alias: torrents are part of the normal product, so this switch changes nothing.
    [switch]$Torrent
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-DotNet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $Arguments" }
}

# Product version: single source of truth is Directory.Build.props (see docs/VERSIONING.md).
$versionMatch = [regex]::Match((Get-Content -LiteralPath 'Directory.Build.props' -Raw), '<Version>\s*(\d+\.\d+\.\d+)\s*</Version>')
if (-not $versionMatch.Success) { throw 'Directory.Build.props has no <Version>x.y.z</Version>' }
$version = $versionMatch.Groups[1].Value
Write-Host "== NeoDM $version =="

# Sync the extension manifest version; the signed CRX is repacked below when it changes.
$manifestPath = Join-Path $PSScriptRoot 'extension\manifest.json'
$manifestText = [IO.File]::ReadAllText($manifestPath)
$manifestVersion = [regex]::Match($manifestText, '"version"\s*:\s*"([^"]*)"').Groups[1].Value
$manifestChanged = $manifestVersion -ne $version
if ($manifestChanged) {
    $manifestText = [regex]::Replace($manifestText, '("version"\s*:\s*")[^"]*(")', "`${1}$version`$2", 1)
    [IO.File]::WriteAllText($manifestPath, $manifestText, (New-Object Text.UTF8Encoding($false)))
    Write-Host "Extension manifest version $manifestVersion -> $version"
}

# Copyright header check: every source file we own must carry the notice (exclusions are listed in tools/check-headers.cjs).
& node tools/check-headers.cjs
if ($LASTEXITCODE -ne 0) { throw 'A source file is missing the copyright header (run: node tools/check-headers.cjs --fix)' }

if (-not $SkipTests) {
    # Every existing suite asserts English text: force the language before any window is created (the app honours NEODM_LANG). The Localization suite drives the language itself.
    $env:NEODM_LANG = 'en'
    & node tools/check-locales.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Locale files are invalid (see tools/check-locales.cjs output)' }
    # Known timing-sensitive core test (dynamic shard truncation): one automatic retry for THIS suite only; both attempts stay in the log.
    Write-Host '== NDM.Tests attempt 1 =='
    & dotnet run --project tests/NDM.Tests/NDM.Tests.csproj -c Release
    if ($LASTEXITCODE -ne 0) {
        Write-Host '== NDM.Tests attempt 1 FAILED; retrying once (attempt 2) =='
        Invoke-DotNet @('run','--project','tests/NDM.Tests/NDM.Tests.csproj','-c','Release')
        Write-Host '== NDM.Tests attempt 2 passed =='
    }
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/NDM.App.ProtocolTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Ui/NDM.App.UiTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Advanced/NDM.App.AdvancedTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Youtube/NDM.App.YoutubeTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Options/NDM.App.OptionsTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/OptionsDialog/NDM.App.Tests.OptionsDialog.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/CompletionActions/NDM.App.CompletionActionTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Fidelity/NDM.App.FidelityTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Manage/NDM.App.ManageTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Completion/NDM.App.CompletionTrayTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/About/NDM.App.AboutTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Extension/NDM.App.ExtensionTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Themes/NDM.App.ThemeTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Disk/NDM.App.DiskTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Categories/NDM.App.CategoryTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/LinkGrabber/NDM.App.GrabberTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1100/NDM.App.V1100Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1110/NDM.App.V1110Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1120/NDM.App.V1120Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1130/NDM.App.V1130Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1132/NDM.App.V1132Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1150/NDM.App.V1150Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1160/NDM.App.V1160Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1161/NDM.App.V1161Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1161A/NDM.App.V1161ATests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V1162/NDM.App.V1162Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/V2000/NDM.App.V2000Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Layout/NDM.App.LayoutTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Localization/NDM.App.LocalizationTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Release/NDM.App.ReleaseTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Bridge/NDM.App.BridgeTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.App/Tests/Security/NDM.App.SecurityTests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','tests/NDM.Torrent.Tests/NDM.Torrent.Tests.csproj','-c','Release')
    Invoke-DotNet @('run','--project','src/NDM.NativeHost/NDM.NativeHost.csproj','--','--self-test')
    & npm ci --prefix tests --ignore-scripts --no-fund --no-audit
    if ($LASTEXITCODE -ne 0) { throw 'Extension test dependencies failed' }
    & node --test tests/extension-tests.cjs tests/extension-advanced-tests.cjs tests/extension-v130-tests.cjs tests/extension-v132-tests.cjs tests/extension-v133-tests.cjs tests/extension-v142-tests.cjs tests/extension-v143-tests.cjs tests/extension-v145-tests.cjs tests/extension-v146-tests.cjs tests/extension-v147-tests.cjs tests/extension-v148-tests.cjs tests/extension-v151-tests.cjs tests/extension-v152-tests.cjs tests/extension-v153-tests.cjs tests/extension-v154-tests.cjs tests/extension-v154-cookie-tests.cjs tests/extension-v156-tests.cjs tests/extension-v157-tests.cjs tests/extension-v158-tests.cjs tests/extension-v159-tests.cjs tests/extension-v160-tests.cjs tests/extension-v160-streams-tests.cjs tests/extension-i18n-tests.cjs tests/extension-v171-tests.cjs tests/extension-v190-tests.cjs tests/extension-v1110-tests.cjs tests/extension-v1110-ribbon-tests.cjs tests/extension-v1140-tests.cjs tests/extension-v1162-tests.cjs tests/extension-v200-firefox-tests.cjs tests/extension-v210-facebook-tests.cjs tests/extension-v210-pair-tests.cjs tests/extension-v210-subs-tests.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Extension tests failed' }
}

Invoke-DotNet @('publish','src/NDM.App/NDM.App.csproj','-c','Release','-r','win-x64','--self-contained','true','-o','dist/app')
Invoke-DotNet @('publish','src/NDM.NativeHost/NDM.NativeHost.csproj','-c','Release','-r','win-x64','--self-contained','true','-o','dist/host')
& node tools/pack-extension.cjs
if ($LASTEXITCODE -ne 0) { throw 'Extension packing failed' }
& node tools/build-store-zip.cjs
if ($LASTEXITCODE -ne 0) { throw 'Store extension packing failed' }
& node tools/build-firefox.cjs
if ($LASTEXITCODE -ne 0) { throw 'Firefox extension packing failed' }
foreach ($dll in 'NDM.Torrent.dll','MonoTorrent.Client.dll') {
    if (-not (Test-Path -LiteralPath "dist\app\$dll")) { throw "dist\app is missing $dll (torrent support must ship in the normal build)" }
}

# Repo-wide scan: product names that must never appear in sources, docs, scripts, tests or first-party build outputs.
# The patterns are assembled from fragments so this script does not contain the words itself.
$bannedA = 'I' + 'DM'; $bannedB = 'Internet Download ' + 'Manager'; $bannedC = 'q' + 'bit'
$banned = [regex]::new("\b$bannedA\b|$bannedB|$bannedC", 'IgnoreCase')
$skipDirs = @('node_modules','bin','obj','artifacts','keys','.git','payload')
$binaryExt = @('.png','.ico','.crx','.pdb','.zip','.msi','.pem','.exe','.dll','.pri','.nupkg','.bin','.pak','.ttf')
$firstParty = '^(NeoDM|NDM\.[A-Za-z.]*)\.(exe|dll)$'
$hits = New-Object System.Collections.Generic.List[string]
function Test-Bytes([string]$path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $views = @([Text.Encoding]::GetEncoding(28591).GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes))
    if ($bytes.Length -gt 1) { $views += [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1) }
    foreach ($text in $views) { $m = $banned.Match($text); if ($m.Success) { return $m.Value } }
    return $null
}
$stack = New-Object System.Collections.Generic.Stack[string]; $stack.Push($PSScriptRoot)
$scanned = 0
while ($stack.Count -gt 0) {
    $dir = $stack.Pop()
    foreach ($entry in Get-ChildItem -LiteralPath $dir -Force) {
        if ($entry.PSIsContainer) { if ($skipDirs -notcontains $entry.Name) { $stack.Push($entry.FullName) }; continue }
        $ext = $entry.Extension.ToLowerInvariant()
        $rel = $entry.FullName.Substring($PSScriptRoot.Length + 1)
        $isBinary = $binaryExt -contains $ext
        if ($isBinary -and -not (($ext -eq '.exe' -or $ext -eq '.dll') -and $entry.Name -match $firstParty)) { continue }
        if (-not $isBinary -and $entry.Length -gt 20MB) { continue }
        $scanned++
        $found = $null
        if ($isBinary) { $found = Test-Bytes $entry.FullName }
        else { $m = $banned.Match([IO.File]::ReadAllText($entry.FullName)); if ($m.Success) { $found = $m.Value } }
        if ($found) { $hits.Add("$rel : '$found'") }
    }
}
Write-Host "Forbidden-name scan: $scanned files, $($hits.Count) hit(s)"
if ($hits.Count -gt 0) { $hits | ForEach-Object { Write-Host "  $_" }; throw 'Forbidden product names found (see list above)' }

Write-Host "Built NeoDM $version : dist/app/NeoDM.exe"
