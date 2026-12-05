param(
    [Parameter(Mandatory)][string]$Apk,
    [Parameter(Mandatory)][string]$ExpectedPackage,
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$Description,
    [Parameter(Mandatory)][string]$AndroidDownloadRoot,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedCertificate,
    [string]$BuildTools = (Join-Path $env:LOCALAPPDATA 'Android/Sdk/build-tools/36.0.0')
)
$ErrorActionPreference='Stop'
$bt=$BuildTools
$file=Get-Item -LiteralPath $Apk
$verified=& "$bt/apksigner.bat" verify --print-certs $file.FullName
if($LASTEXITCODE){throw "APK signature verification failed for $Name"}
$cert=@($verified | Select-String '^Signer #\d+ certificate SHA-256 digest: ([0-9a-fA-F]{64})$')
if($cert.Count -ne 1){throw "Expected one APK signer for $Name"}
$signer=$cert[0].Matches[0].Groups[1].Value.ToLowerInvariant()
if($ExpectedCertificate -and $signer -ine $ExpectedCertificate){
    throw "The Android package does not use the approved release certificate for $Name"
}
$badging=& "$bt/aapt.exe" dump badging $file.FullName
if($LASTEXITCODE){throw "Cannot read APK for $Name"}
$pkg=($badging|Select-String "^package: name='([^']+)' versionCode='(\d+)' versionName='([^']+)'").Matches
if(!$pkg -or $pkg.Groups[1].Value -cne $ExpectedPackage){throw "Unexpected Android package for $Name"}
$code=[long]$pkg.Groups[2].Value
$version=$pkg.Groups[3].Value
$sha=(Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$folder=Join-Path $AndroidDownloadRoot "$ExpectedPackage/$code"
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$target=Join-Path $folder $file.Name
if(Test-Path -LiteralPath $target){
    if((Get-FileHash $target).Hash -ne $sha){throw "Refusing to replace an existing release $ExpectedPackage $code"}
}else{
    Copy-Item -LiteralPath $file.FullName -Destination ($target+'.new')
    if((Get-FileHash -LiteralPath ($target+'.new')).Hash -ne $sha){throw "Staging failed for $Name"}
    [IO.File]::Move($target+'.new',$target)
}
[pscustomobject]@{name=$Name;package=$ExpectedPackage;version=$version;code=$code;description=$Description;bytes=$file.Length;
    sha256=$sha;certificate=$signer;url="https://afrosoftware.com/downloads/android/$ExpectedPackage/$code/"+[uri]::EscapeDataString($file.Name)}
