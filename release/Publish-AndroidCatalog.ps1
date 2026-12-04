param([Parameter(Mandatory)][string]$Metadata,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$apps=@(Get-Content -LiteralPath $Metadata -Raw | ConvertFrom-Json)
if(!$apps -or ($apps.package | Select-Object -Unique).Count -ne $apps.Count){throw 'Empty or duplicate package list'}
foreach($app in $apps){
    if($app.sha256 -notmatch '^[a-f0-9]{64}$' -or $app.certificate -notmatch '^[a-f0-9]{64}$' -or
       $app.code -lt 1 -or $app.bytes -lt 1 -or $app.url -notlike 'https://afrosoftware.com/downloads/android/*'){throw "Invalid release for $($app.name)"}
}
$payload=[Text.Encoding]::UTF8.GetBytes((@{channel='afrosoftware-android-v1';apps=$apps} | ConvertTo-Json -Depth 5 -Compress))
$key=[Security.Cryptography.CngKey]::Open('AfroSoftware Desktop Suite Release 1')
$rsa=[Security.Cryptography.RSACng]::new($key)
try {
    $pinned=[Security.Cryptography.RSA]::Create()
    try {
        $pinned.ImportFromPem((Get-Content "$PSScriptRoot/../android/src/main/assets/release-public.pem" -Raw))
        if([Convert]::ToBase64String($rsa.ExportSubjectPublicKeyInfo()) -cne [Convert]::ToBase64String($pinned.ExportSubjectPublicKeyInfo())){throw 'Catalog key mismatch'}
    } finally {$pinned.Dispose()}
    $sig=$rsa.SignData($payload,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $envelope=@{payload=[Convert]::ToBase64String($payload);signature=[Convert]::ToBase64String($sig)} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($Output+'.new',$envelope)
    [IO.File]::Move($Output+'.new',$Output,$true)
} finally {$rsa.Dispose();$key.Dispose()}
