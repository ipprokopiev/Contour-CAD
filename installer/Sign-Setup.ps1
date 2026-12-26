# Requires PowerShell 7 on the Windows release machine.
using namespace System.Security.Cryptography
param([string]$Setup, [switch]$Initialize)
$ErrorActionPreference = 'Stop'
$name = 'ContourCAD-Release-1'
$public = Join-Path $PSScriptRoot 'update-public.pem'
if ($Initialize) {
    if ((Test-Path -LiteralPath $public) -or [CngKey]::Exists($name)) { throw "Release key already configured" }
    $options = [CngKeyCreationParameters]::new()
    $options.KeyUsage = [CngKeyUsages]::Signing
    $options.ExportPolicy = [CngExportPolicies]::AllowExport
    $key = [CngKey]::Create([CngAlgorithm]::ECDsaP256, $name, $options)
} else {
    $key = [CngKey]::Open($name)
}
$signer = [ECDsaCng]::new($key)
try {
    if ($Initialize) {
        [IO.File]::WriteAllText($public, $signer.ExportSubjectPublicKeyInfoPem())
        return
    }
    if ($signer.ExportSubjectPublicKeyInfoPem().Trim() -ne (Get-Content $public -Raw).Replace("`r","").Trim()) { throw "Wrong signing key" }
    $file = Get-Item -LiteralPath $Setup
    if ($file.Name -cnotmatch '^Contour-CAD-([0-9]+\.[0-9]+\.[0-9]+)-Setup-x64\.exe$' -or
        $file.VersionInfo.FileVersion.Trim() -ne "$($Matches[1]).0") { throw "Setup name or version mismatch" }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $message = [Text.Encoding]::UTF8.GetBytes($file.Name + "`n" + $hash)
    $signature = $signer.SignData($message,[HashAlgorithmName]::SHA256,[DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
    [IO.File]::WriteAllBytes($file.FullName + '.sig',$signature)
    [IO.File]::WriteAllText($file.FullName + '.sha256',"$hash  $($file.Name)`n")
} finally {
    $signer.Dispose()
    $key.Dispose()
}
