# Run in PowerShell 7 from a clean checkout after preparing the portable runtime.
param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Artifacts,
    [Parameter(Mandatory)][string]$BuildDirectory,
    [string]$RuntimeVersion='10.0.16'
)
$ErrorActionPreference='Stop'
$project = Join-Path $PSScriptRoot '../Contour.csproj'
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a numeric project version' }
$compilerPath=(Resolve-Path -LiteralPath $Compiler).Path
$out=(Resolve-Path -LiteralPath $Artifacts).Path
$runtimePath=(Resolve-Path -LiteralPath $Runtime).Path
if (!(Test-Path -LiteralPath "$runtimePath/python.exe")) { throw 'Missing runtime' }
if (Test-Path -LiteralPath $BuildDirectory) { throw 'Use a new empty build directory' }
$payload=(New-Item $BuildDirectory -ItemType Directory).FullName
dotnet publish $project -c Release -o $payload --self-contained true -r win-x64 "-p:RuntimeFrameworkVersion=$RuntimeVersion" -p:DebugType=None
if ($LASTEXITCODE) { throw 'Publish failed' }
Copy-Item -LiteralPath $runtimePath -Destination "$payload/runtime" -Recurse
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
foreach ($component in 'netcore','windowsdesktop') {
    $label = if ($component -eq 'netcore') { 'dotnet' } else { 'desktop' }
    $folder = New-Item "$payload/notices/$label" -ItemType Directory -Force
    Get-ChildItem "$packages/microsoft.$component.app.runtime.win-x64/$RuntimeVersion" -File |
        Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)' | Copy-Item -Destination $folder.FullName
    if (!(Get-ChildItem $folder.FullName -File)) { throw "Missing $component notices" }
}
$bad=Get-ChildItem -LiteralPath $payload -Recurse -File -Force |
    Where-Object { $_.Extension -in '.pyc','.pdb','.pfx','.pem','.key' -or $_.Name -in '.env','direct_url.json','DELVEWHEEL' }
if ($bad) { throw "Unexpected files in package: $bad" }
& $compilerPath /Q "/DAppVersion=$version" "/DPayload=$payload" "/DArtifacts=$out" "$PSScriptRoot/Contour.iss"
if ($LASTEXITCODE) { throw 'Setup build failed' }
$setup=Join-Path $out "Contour-CAD-$version-Setup-x64.exe"
Get-Item -LiteralPath $setup | Select-Object Name,Length
