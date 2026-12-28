param([Parameter(Mandatory)][string]$Tag)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$version = ([xml](Get-Content FigureTools.csproj -Raw)).Project.PropertyGroup.Version
if ($Tag -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+$' -or $Tag -cne "v$version") {
    throw "标签必须与项目版本 v$version 一致"
}
function RunDotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $args" }
}
$work = Join-Path "$PWD/obj" ("package-" + [guid]::NewGuid().ToString('N'))
$folder = "$work/app"
RunDotnet publish FigureTools.csproj -c Release -r win-x64 --self-contained true "-p:DebugType=None" -o $folder
RunDotnet build Plugins/IdCard/IdCard.csproj -c Release -o "$work/card"
RunDotnet build Example/Example.csproj -c Release -o "$work/example"
New-Item -ItemType Directory "$folder/plugins" | Out-Null
Copy-Item "$work/card/IdCardPlugin.dll","$work/example/Example.dll" "$folder/plugins"
Copy-Item README.md,LICENSE $folder
New-Item -ItemType Directory "$folder/docs/images","$folder/Assets" | Out-Null
Copy-Item docs/images/quick-start.gif "$folder/docs/images"
Copy-Item Assets/FigureTools.png "$folder/Assets"
New-Item -ItemType Directory releases -Force | Out-Null
$zip = "releases/FigureTools-$version-win-x64.zip"
Compress-Archive -Path "$folder/*" -DestinationPath $zip -Force
Expand-Archive $zip "$work/check"
foreach ($name in 'FigureTools.exe','coreclr.dll','PresentationFramework.dll','plugins/IdCardPlugin.dll','plugins/Example.dll') {
    if (!(Test-Path "$work/check/$name")) { throw "Missing $name" }
}
$test = Start-Process "$work/check/FigureTools.exe" -ArgumentList '--self-test' -PassThru -WindowStyle Hidden
if (!$test.WaitForExit(60000) -or $test.ExitCode -ne 0) { throw "压缩包自测失败" }
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii

