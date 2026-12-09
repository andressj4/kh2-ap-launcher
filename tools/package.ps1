# Builds the release zip: the launcher, the CLI and the OpenKH components it needs, ready to use.
#   pwsh tools/package.ps1 -Version 1.2.0
# Output: out/KH2-AP-Launcher-v<Version>.zip  (out/ is gitignored)
#
# The OpenKH files are taken from the pinned official OpenKH release and checked one by one against the
# SHA256 list in src/Setup.cs (the same code the launcher uses when they are missing).
# LuaBackend (GPL-3.0) is not bundled: the launcher downloads it from its official release during setup.
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$OpenKhApps = (Join-Path $PSScriptRoot '..\..\OpenKH\Apps')
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..')
$out = Join-Path $repo 'out'
$pkg = Join-Path $out 'KH2-AP-Launcher'
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory $pkg | Out-Null

$common = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'false', '-p:PublishSingleFile=true', '-p:DebugType=none', "-p:OpenKhApps=$OpenKhApps", '--nologo')
$tmp = Join-Path $out 'publish'
dotnet publish (Join-Path $repo 'ui\FastSeedUI.csproj') @common -o (Join-Path $tmp 'ui')
if ($LASTEXITCODE) { throw 'UI publish failed' }
dotnet publish (Join-Path $repo 'src\FastSeed.csproj') @common -o (Join-Path $tmp 'cli')
if ($LASTEXITCODE) { throw 'CLI publish failed' }
Copy-Item (Join-Path $tmp 'ui\FastSeedUI.exe') (Join-Path $pkg 'KH2-AP-Launcher.exe')
Copy-Item (Join-Path $tmp 'cli\FastSeed.exe') (Join-Path $pkg 'fastseed-cli.exe')
Copy-Item (Join-Path $repo 'LICENSE') (Join-Path $pkg 'LICENSE.txt')
Copy-Item (Join-Path $repo 'NOTICE') (Join-Path $pkg 'NOTICE.txt')

# OpenKH components: downloaded and verified by the CLI itself.
$openkh = Join-Path $pkg 'OpenKH'
& (Join-Path $pkg 'fastseed-cli.exe') setup --steps=download "--root=$openkh" --lang=en
if ($LASTEXITCODE) { throw 'OpenKH download failed' }
$commit = (Select-String -Path (Join-Path $repo 'src\Setup.cs') -Pattern 'OpenKhCommit = "([0-9a-f]{40})"').Matches[0].Groups[1].Value
foreach ($f in 'LICENSE', 'NOTICE') {
    Invoke-WebRequest "https://raw.githubusercontent.com/OpenKH/OpenKh/$commit/$f" -OutFile (Join-Path $openkh "$f.txt")
}
@"
These files come unmodified from OpenKH ($((Select-String -Path (Join-Path $repo 'src\Setup.cs') -Pattern 'OpenKhVersion = "([^"]+)"').Matches[0].Groups[1].Value), https://github.com/OpenKH/OpenKh, commit $commit),
licensed under the Apache License 2.0 (LICENSE.txt, NOTICE.txt). KH2 AP Launcher uses them to build mods,
extract the game data and install Panacea. The first-time setup also puts the game data and your mods here.
"@ | Set-Content (Join-Path $openkh 'README.txt')

$zip = Join-Path $out "KH2-AP-Launcher-v$Version.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $pkg -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $tmp -Recurse -Force
"{0}  ({1:0.0} MB)" -f $zip, ((Get-Item $zip).Length / 1MB)
