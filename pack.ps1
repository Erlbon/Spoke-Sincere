# Builds the files of a release into .\release: the setup, the zip, a small zip without .NET for Roda, which gives its Spokes
# one .NET 10 to share, and SHA256SUMS, which Roda's Spoke manager checks (2623B). The setup needs NSIS (https://nsis.sourceforge.io); without it, only the zip is made, except on GitHub.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$name = "Spoke-Sincere-$version-win-x64"
if (Test-Path release) { Remove-Item release -Recurse -Force }
$dir = "$PSScriptRoot\release\$name"
foreach ($withDotNet in $true, $false) {
    $to = if ($withDotNet) { $dir } else { "$dir-net10" }
    foreach ($project in 'src\Sincere.Cli\Sincere.Cli.csproj', 'src\Sincere.App\Sincere.App.csproj') {
        dotnet publish $project -c Release --self-contained $withDotNet.ToString().ToLowerInvariant() -o $to -p:DebugType=none
        if ($LASTEXITCODE -ne 0) { throw "Building $project failed." }
    }
    Remove-Item "$to\*.pdb"
    Copy-Item README.md, LICENSE, THIRD-PARTY-NOTICES.md $to
    Compress-Archive $to "$to.zip"
}

# Roda copies this one to Program Files, for the sensors that need an administrator: only the command line, with no folder around it.
Compress-Archive "$dir\sincere.exe", LICENSE, THIRD-PARTY-NOTICES.md "$PSScriptRoot\release\Spoke-Sincere-$version-sensors.zip"

$makensis = @($env:MAKENSIS, (Get-Command makensis -ErrorAction SilentlyContinue).Source, "${env:ProgramFiles(x86)}\NSIS\makensis.exe") |
    Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if ($makensis) {
    $four = (@($version.Split('.')) + '0', '0')[0..3] -join '.'
    & $makensis /V2 /INPUTCHARSET UTF8 "/DVERSION=$version" "/DVERSION4=$four" "/DSRCDIR=$dir" "/DOUTFILE=$PSScriptRoot\release\SincereSetup-$version.exe" installer\Spoke-Sincere.nsi
    if ($LASTEXITCODE -ne 0) { throw 'Making the setup failed.' }
}
elseif ($env:GITHUB_ACTIONS) { throw 'NSIS is not here, so the setup cannot be made.' }
else { Write-Warning 'NSIS is not here, so no setup was made.' }
Remove-Item $dir, "$dir-net10" -Recurse

# The form sha256sum writes: hash, two spaces, name, and a plain line feed.
$sums = Get-ChildItem release -File | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)`n" }
[IO.File]::WriteAllText("$PSScriptRoot\release\SHA256SUMS", -join $sums)
Get-ChildItem release
