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
New-Item -Force -ItemType Directory "$folder/plugins" | Out-Null
Copy-Item "$work/card/IdCardPlugin.dll","$work/example/Example.dll" "$folder/plugins"
Copy-Item README.md,LICENSE $folder
New-Item -ItemType Directory "$folder/docs/images","$folder/Assets" | Out-Null
Copy-Item docs/images/quick-start.gif "$folder/docs/images"
Copy-Item Assets/FigureTools.png "$folder/Assets"
New-Item -ItemType Directory releases -Force | Out-Null
$zip = "releases/FigureTools-$version-win-x64.zip"
Compress-Archive -Path "$folder/*" -DestinationPath $zip -Force
Expand-Archive $zip "$work/check"
foreach ($name in 'FigureTools.exe','coreclr.dll','PresentationFramework.dll','plugins/IdCardPlugin.dll','plugins/FigureTools.Standard.dll','plugins/ScreenshotPlugin.dll','plugins/ClipboardPlugin.dll','plugins/Example.dll') {
    if (!(Test-Path "$work/check/$name")) { throw "Missing $name" }
}
$test = Start-Process "$work/check/FigureTools.exe" -ArgumentList '--self-test' -PassThru -WindowStyle Hidden
if (!$test.WaitForExit(60000) -or $test.ExitCode -ne 0) { throw "压缩包自测失败" }
if (!$env:GITHUB_ACTIONS) { Write-Host "本地生成安装包，安装和卸载测试仅在 CI 执行。" }
$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
if (!(Test-Path $compiler)) { $compiler = (Get-Command ISCC.exe -ErrorAction Stop).Source }
& $compiler /Qp "/DAppVersionNumber=$version" "/DPayload=$work\check" installer/FigureTools.iss
if ($LASTEXITCODE -ne 0) { throw "安装包编译失败" }
$setup = "releases/FigureTools-$version-win-x64-setup.exe"
function RunInstaller($file, $arguments) {
    $process = Start-Process $file -ArgumentList $arguments -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "安装或卸载失败 $file" }
}
if ($env:GITHUB_ACTIONS -eq "true") {
$installed = "$work/installed"
RunInstaller $setup "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=""$installed"""
RunInstaller "$installed/FigureTools.exe" "--self-test"
$running = Start-Process "$installed/FigureTools.exe" -PassThru
try {
    if (!$running.WaitForInputIdle(30000) -or $running.HasExited) { throw "托盘程序启动失败" }
    RunInstaller "$installed/unins000.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART"
    if (!$running.WaitForExit(5000) -or $running.ExitCode -ne 0) { throw "卸载时未正常退出" }
} finally {
    if (!$running.HasExited) { $running.Kill() }
}
if (Test-Path "$installed/FigureTools.exe") { throw "卸载检查失败" }
}
foreach ($file in $zip,$setup) {
    $hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $file -Leaf)" | Set-Content "$file.sha256" -Encoding ascii
}
