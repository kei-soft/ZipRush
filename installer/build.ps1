# ZipRush 설치 파일(ZipRush-Setup.msi)을 만든다. 사용: powershell -File build.ps1
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# 1) .NET 런타임이 없는 PC에서도 돌도록 런타임 포함 단일 exe로 게시
dotnet publish ..\src\ZipRush.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o staging
if ($LASTEXITCODE) { throw "publish 실패" }

# 2) WiX로 MSI 만들기
if (-not (Test-Path .tools\wix.exe)) { dotnet tool install wix --version 5.0.2 --tool-path .tools }
$v = (& .\.tools\wix.exe --version).Split('+')[0]
& .\.tools\wix.exe extension add -g "WixToolset.UI.wixext/$v"
# 버전은 src\ZipRush.csproj의 <Version> 한 곳에서만 관리한다 (exe 파일 버전, 사이드바 표시, 설치 파일이 모두 이 값)
$ver = ([xml](Get-Content ..\src\ZipRush.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
& .\.tools\wix.exe build Product.wxs -d Version=$ver -arch x64 -ext "WixToolset.UI.wixext/$v" -culture ko-KR -o ZipRush-Setup.msi
if ($LASTEXITCODE) { throw "wix build 실패" }
# 3) .msi는 탐색기에서 항상 기본 설치 아이콘으로 보이므로, ZipRush 아이콘이 박힌 setup.exe로 한 번 더 감싼다 (현재 사용자 전용, 관리자 권한 불필요)
& .\.tools\wix.exe extension add -g "WixToolset.BootstrapperApplications.wixext/$v"
& .\.tools\wix.exe build Bundle.wxs -d Version=$ver -arch x64 -ext "WixToolset.BootstrapperApplications.wixext/$v" -o ZipRush-Setup.exe
if ($LASTEXITCODE) { throw "bundle build 실패" }
Get-Item ZipRush-Setup.msi, ZipRush-Setup.exe | Select-Object Name, @{n='MB'; e={[math]::Round($_.Length / 1MB, 1)}}

