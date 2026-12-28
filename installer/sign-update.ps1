<#
    Makes the signed update list of a release: update.json (version, product, and the name, size and SHA-256 of both setups)
    and update.json.sig (docs/PLAN.md "One-press update"). Installed gyms accept a release only with it. Any platform (pwsh):

      ./installer/sign-update.ps1 -SetupsDir release -Version 0.9.0          signs; the private key is in UPDATE_SIGNING_KEY
      ./installer/sign-update.ps1 -NewKey -OutFile update-key.pem            makes a key pair: the private key goes to the
                                                                            file, the public key is printed

    UPDATE_SIGNING_KEY is the text of the private key file (PEM, ECDSA P-256). It is never printed or written anywhere. The
    signature is checked with the public keys in the product file before the script ends: a list that the installed programs
    would refuse is never left behind.
#>
param(
    [string]$SetupsDir,
    [string]$Version,
    [string]$ProductFile = (Join-Path $PSScriptRoot 'product.json'),
    [switch]$NewKey,
    [string]$OutFile
)

$ErrorActionPreference = 'Stop'

if ($NewKey) {
    if (-not $OutFile) { throw 'Give -OutFile: where the private key goes.' }
    if (Test-Path $OutFile) { throw "$OutFile exists already: not overwritten." }
    $key = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
    [System.IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile), $key.ExportPkcs8PrivateKeyPem() + "`n")
    [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
    return
}

if (-not $SetupsDir -or $Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Give -SetupsDir and -Version x.y.z.' }
$product = Get-Content -Raw $ProductFile | ConvertFrom-Json
$publicKeys = @($product.publicKeys | Where-Object { $_ })
if ($publicKeys.Count -eq 0) {
    throw "No update list: $ProductFile has no public key yet. See docs/PLAN.md `"One-press update`", `"The key and the approval`"."
}
if (-not $env:UPDATE_SIGNING_KEY) {
    throw 'No update list: the secret UPDATE_SIGNING_KEY is missing, and an unsigned list is never published. See docs/PLAN.md "One-press update", "The key and the approval".'
}

$files = foreach ($role in 'server', 'station') {
    $file = Get-Item (Join-Path $SetupsDir "$($product.$role.setupName)-$Version.exe")
    [ordered]@{ role = $role; name = $file.Name; size = $file.Length; sha256 = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
}
$list = [ordered]@{
    format = 1; product = $product.id; version = $Version
    publishedAt = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:sszzz', [cultureinfo]::InvariantCulture); files = @($files)
}
$content = [System.Text.UTF8Encoding]::new($false).GetBytes(($list | ConvertTo-Json -Depth 5))

$sha256 = [System.Security.Cryptography.HashAlgorithmName]::SHA256
$der = [System.Security.Cryptography.DSASignatureFormat]::Rfc3279DerSequence
$key = [System.Security.Cryptography.ECDsa]::Create()
try {
    $key.ImportFromPem($env:UPDATE_SIGNING_KEY)
    if ($key.KeySize -ne 256) { throw 'wrong size' }
    $signature = $key.SignData($content, $sha256, $der)
} catch {
    throw 'UPDATE_SIGNING_KEY is not an ECDSA P-256 private key (PEM).'   # without the reason: it could quote the key
} finally {
    $key.Dispose()
}

$accepted = $false
foreach ($text in $publicKeys) {
    $check = [System.Security.Cryptography.ECDsa]::Create()
    $read = 0
    $check.ImportSubjectPublicKeyInfo([Convert]::FromBase64String($text), [ref]$read)
    if ($check.VerifyData($content, $signature, $sha256, $der)) { $accepted = $true }
    $check.Dispose()
}
if (-not $accepted) { throw "UPDATE_SIGNING_KEY does not belong to a public key in ${ProductFile}: the installed programs would refuse this release." }

[System.IO.File]::WriteAllBytes((Join-Path (Resolve-Path $SetupsDir) 'update.json'), $content)
[System.IO.File]::WriteAllText((Join-Path (Resolve-Path $SetupsDir) 'update.json.sig'), [Convert]::ToBase64String($signature) + "`n")
Write-Host "Signed the update list of $($product.name) ${Version}:"
$files | ForEach-Object { Write-Host "  $($_.sha256)  $($_.name)  ($($_.size) bytes)" }
