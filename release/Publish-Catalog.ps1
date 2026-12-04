param([Parameter(Mandatory)][string]$InstallerDirectory,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$products=Get-Content -Raw (Join-Path $PSScriptRoot 'products.json') | ConvertFrom-Json
foreach($p in $products){
    $p | Add-Member -NotePropertyName sha256 -NotePropertyValue ''
    $p | Add-Member -NotePropertyName bytes -NotePropertyValue 0L
    if($p.url){
        $file=Get-Item -LiteralPath (Join-Path $InstallerDirectory ([URI]::UnescapeDataString(([uri]$p.url).Segments[-1])))
        $p.sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $p.bytes=$file.Length
    }
}
$payload=[Text.Encoding]::UTF8.GetBytes(($products | ConvertTo-Json -AsArray -Compress))
$key=[Security.Cryptography.CngKey]::Open('AfroSoftware Desktop Suite Release 1')
$rsa=[Security.Cryptography.RSACng]::new($key)
try {
    if ($rsa.ExportSubjectPublicKeyInfoPem().Trim() -ne (Get-Content "$PSScriptRoot/../src/release-public.pem" -Raw).Trim()){throw 'Release key mismatch'}
    $sig=$rsa.SignData($payload,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $doc=@{payload=[Convert]::ToBase64String($payload);signature=[Convert]::ToBase64String($sig)} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($Output+'.tmp',$doc)
    [IO.File]::Move($Output+'.tmp',$Output,$true)
}finally{$rsa.Dispose();$key.Dispose()}

