<#
    Puts the first update address (the owner's server) into the product file of a build (docs/PLAN.md "One-press update",
    "The addresses"):

      $env:UPDATE_ADDRESS = '<folder>'; ./installer/set-update-address.ps1 -OutFile product.json [-Tag v0.9.0]

    The address comes only from UPDATE_ADDRESS (in CI the secret of that name), never from the repository, and is never
    printed. Without it the product file stays as it is (GitHub only) - except for a normal version tag, which stops here.
#>
param(
    [string]$ProductFile = (Join-Path $PSScriptRoot 'product.json'),
    [Parameter(Mandatory = $true)][string]$OutFile,
    [string]$Tag = ''
)

$ErrorActionPreference = 'Stop'
$address = "$env:UPDATE_ADDRESS".Trim()
if (-not $address) {
    if ($Tag -and -not $Tag.Contains('-')) {
        throw "UPDATE_ADDRESS is missing: release $Tag would not know the owner's server. Add the repository secret (docs/PLAN.md `"One-press update`", `"The addresses`"), then run this job again."
    }
    Copy-Item $ProductFile $OutFile
    Write-Host 'No UPDATE_ADDRESS: this build knows only the addresses of the product file.'
    return
}

$uri = $null
if (-not [Uri]::TryCreate($address, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -notin 'http', 'https' -or $uri.UserInfo -or $uri.Query -or $uri.Fragment) {
    throw 'UPDATE_ADDRESS is not the address of a folder: http:// or https://, without a login, "?" or "#".'
}

$product = Get-Content -Raw $ProductFile | ConvertFrom-Json
$first = $uri.AbsoluteUri.TrimEnd('/') + '/'
$product.updateAddresses = @($first) + @($product.updateAddresses | Where-Object { $_ -ne $first })
$product | ConvertTo-Json -Depth 8 | Set-Content $OutFile -Encoding utf8
Write-Host "The first address is set; this build knows $($product.updateAddresses.Count) addresses."
