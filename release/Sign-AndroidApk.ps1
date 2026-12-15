param(
    [Parameter(Mandatory)][ValidateSet('afrosoftware','lifeman-notes','maildesk','ispvu','voicepage')][string]$App,
    [Parameter(Mandatory)][string]$UnsignedApk,
    [Parameter(Mandatory)][string]$Output,
    [string]$KeyDirectory='C:\ProgramData\AfrosoftwareAppSigning',
    [switch]$CreateKey
)
$ErrorActionPreference='Stop'
$inputPath=(Resolve-Path -LiteralPath $UnsignedApk).Path
$folder=(Resolve-Path -LiteralPath $KeyDirectory).Path
$key=Join-Path $folder "$App-android.p12"
$wrapped=Join-Path $folder "$App-android.dpapi"
$tools=Join-Path $env:LOCALAPPDATA 'Android/Sdk/build-tools/36.0.0'
try {
    if (!(Test-Path $key) -and !(Test-Path $wrapped) -and $CreateKey) {
        $env:AFRO_APK_PASS=[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(36))
        $protected=ConvertTo-SecureString $env:AFRO_APK_PASS -AsPlainText -Force | ConvertFrom-SecureString
        [IO.File]::WriteAllText($wrapped,$protected)
        & keytool -genkeypair -storetype PKCS12 -alias release -keystore $key -storepass:env AFRO_APK_PASS -keyalg RSA -keysize 3072 -validity 11000 -dname "CN=$App Android, O=AfroSoftware"
        if ($LASTEXITCODE) { throw 'Release key generation failed' }
    }
    if (!(Test-Path $key) -or !(Test-Path $wrapped)) { throw "Missing release identity for $App" }
    $protected=Get-Content -Raw -LiteralPath $wrapped | ConvertTo-SecureString
    $env:AFRO_APK_PASS=[Net.NetworkCredential]::new('',$protected).Password
    & "$tools/apksigner.bat" sign --ks $key --ks-key-alias release --ks-pass env:AFRO_APK_PASS --v4-signing-enabled false --out $Output $inputPath
    if ($LASTEXITCODE) { throw 'APK signing failed' }
    & "$tools/apksigner.bat" verify --verbose $Output
    if ($LASTEXITCODE) { throw 'APK verification failed' }
} finally { Remove-Item Env:AFRO_APK_PASS -ErrorAction SilentlyContinue }
