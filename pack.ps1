# Builds the files of a release into .\release: one zip, and SHA256SUMS, which Roda's Spoke manager checks (2623B).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$name = "Spoke-Sincere-$version-win-x64"
if (Test-Path release) { Remove-Item release -Recurse -Force }
$dir = "release\$name"
foreach ($project in 'src\Sincere.Cli\Sincere.Cli.csproj', 'src\Sincere.App\Sincere.App.csproj') {
    dotnet publish $project -c Release -o $dir -p:DebugType=none
    if ($LASTEXITCODE -ne 0) { throw "Building $project failed." }
}
Remove-Item "$dir\*.pdb"
Copy-Item README.md, LICENSE, THIRD-PARTY-NOTICES.md $dir
Compress-Archive $dir "release\$name.zip"
Remove-Item $dir -Recurse
# The form sha256sum writes: hash, two spaces, name, and a plain line feed.
$hash = (Get-FileHash "release\$name.zip" -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$PSScriptRoot\release\SHA256SUMS", "$hash  $name.zip`n")
Get-ChildItem release
