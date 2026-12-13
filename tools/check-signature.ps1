param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference = 'Stop'
$sig = Get-AuthenticodeSignature -LiteralPath $Path
Write-Host "$Path : $($sig.Status)"
if ($env:REQUIRE_SIGNATURE -eq 'true') {
    if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or !$env:EXPECTED_SIGNER -or
        $sig.SignerCertificate.Thumbprint -ne $env:EXPECTED_SIGNER) {
        throw 'Expected a timestamped signature by the configured certificate.'
    }
} elseif ($sig.Status -notin @('Valid','NotSigned')) { throw 'Invalid signature' }
