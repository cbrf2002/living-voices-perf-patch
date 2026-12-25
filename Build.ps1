param(
    [string] $MeitouBin = "$env:LOCALAPPDATA\Meitou\versions\0.49.1",
    [string] $LivingVoicesBin = "${env:ProgramFiles(x86)}\Steam\steamapps\workshop\content\233860\3853166507",
    [string] $FiefdomBin = "${env:ProgramFiles(x86)}\Steam\steamapps\workshop\content\233860\3843652260",
    [switch] $Verify
)

$ErrorActionPreference = 'Stop'
$expected = @{
    (Join-Path $MeitouBin 'MeitouClient.dll') = 'B9DD950A33D804C146D26A92FBDE5B4604DA7831F936C894E4D0F06D9ED76B72'
    (Join-Path $MeitouBin 'Meitou.Simulation.dll') = 'D0F4EE1730D81D61E59BA877F7609C928D68AA9CD93EB0238446AA3D03333A97'
    (Join-Path $MeitouBin 'Meitou.Core.dll') = '5050A17A34637B91DD807D58C6B4A305793E9CE40B9155AE764F812194B7DFC6'
    (Join-Path $MeitouBin 'Meitou.Data.dll') = '18F3FEB985E85FD5D4E72B348FD5308623F24DED5D86A89837459D47B8CF1D96'
    (Join-Path $MeitouBin '0Harmony.dll') = '8C91FCA602D5D5B98BB6002B5092FCD6CD0A64DC5E91F267FEC58BC6C9D2BA88'
    (Join-Path $LivingVoicesBin 'LivingVoices.dll') = 'DC0ABB661600B7A0AA1BA809A365307A3ABB7D4A8DECC652E66A8CDB743B4649'
    (Join-Path $LivingVoicesBin 'LivingVoices.Net.dll') = '7AE6611DE89098E55C55D6687F8F2716025D6D3051339F4A2A5024D5B3D2739D'
    (Join-Path $FiefdomBin 'Fiefdom.dll') = '43009B79EA8A1F577457984BA3563F788F571DB827E93D7006FFF1A10AAA0BA8'
}
foreach ($file in $expected.Keys) {
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected[$file]) {
        throw "Installed assembly differs from the verified build: $file"
    }
}

$project = if ($Verify) { 'tests/Verify.csproj' } else { 'src/LivingVoicesPerf.csproj' }
dotnet build (Join-Path $PSScriptRoot $project) -c Release --nologo --disable-build-servers `
    "-p:MeitouBin=$MeitouBin" "-p:LivingVoicesBin=$LivingVoicesBin" "-p:FiefdomBin=$FiefdomBin" -p:NuGetAudit=false
if ($LASTEXITCODE) { throw "Release build failed with exit code $LASTEXITCODE." }
if ($Verify) {
    dotnet (Join-Path $PSScriptRoot 'tests/bin/Release/net11.0/Verify.dll')
    if ($LASTEXITCODE) { throw "Verification failed with exit code $LASTEXITCODE." }
}

$name = 'Living Voices Performance Hotfix'
$stage = Join-Path $PSScriptRoot 'stage'
$folder = Join-Path $stage $name
New-Item -ItemType Directory -Path $folder -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src/bin/Release/net11.0/LivingVoicesPerf.dll') -Destination $folder
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src/meitou.json') -Destination $folder

# FCS v16 header, four length-prefixed strings, next ID and zero records.
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $folder "$name.mod")))
try {
    $writer.Write([int]16)
    $writer.Write([int]1)
    foreach ($value in @('', 'Speeds up the Living Voices kinship inspector on Meitou 0.49.1. Enable after Living Voices.', 'Living Voices.mod', '')) {
        $bytes = [Text.Encoding]::UTF8.GetBytes($value)
        $writer.Write([int]$bytes.Length)
        $writer.Write($bytes)
    }
    $writer.Write([int]1)
    $writer.Write([int]0)
} finally { $writer.Dispose() }

$names = @("$name.mod", 'LivingVoicesPerf.dll', 'meitou.json')
$currentNames = @(Get-ChildItem -LiteralPath $folder -Force | ForEach-Object Name)
if (Compare-Object ($names | Sort-Object) ($currentNames | Sort-Object)) {
    throw "Unexpected files in $folder. Stage into a folder containing only the three mod files."
}
$zip = Join-Path $stage 'Living-Voices-Performance-Hotfix-1.0.0.zip'
Compress-Archive -LiteralPath $folder -DestinationPath $zip -Force
$files = @($zip) + @($names | ForEach-Object { Join-Path $folder $_ })
$files | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath $_).Hash, [IO.Path]::GetRelativePath($stage, $_) } |
    Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Encoding ascii
Write-Output $zip
