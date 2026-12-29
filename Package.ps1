param(
    [ValidateSet('all','x64','arm64')][string]$Arch = 'all'
)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot

function Assert-PeMachine([string]$Path, [uint16]$Expected, [string]$Label) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $peOff = [BitConverter]::ToInt32($bytes, 0x3C)
    $machine = [BitConverter]::ToUInt16($bytes, $peOff + 4)
    if ($machine -ne $Expected) {
        throw ("PE architecture mismatch for {0}: expected 0x{1:X4}, got 0x{2:X4}" -f $Label, $Expected, $machine)
    }
}

$stages = New-Object System.Collections.Generic.List[string]
try {
    Assert-PeMachine (Resolve-Path 'src/native/WebView2Loader.dll').Path 0x8664 'x64 WebView2Loader.dll'
    Assert-PeMachine (Resolve-Path 'src/native-arm64/WebView2Loader.dll').Path 0xAA64 'arm64 WebView2Loader.dll'

    & ./src/Build.ps1 -TestBuild -Arch x64
    & ./tests/ProductTests.exe
    if($LASTEXITCODE){throw 'Test failed'}

    $out = New-Item -ItemType Directory -Path 'dist' -Force
    $targets = if ($Arch -eq 'all') { @('x64','arm64') } else { @($Arch) }
    $artifacts = New-Object System.Collections.Generic.List[string]

    foreach ($t in $targets) {
        $stage = New-Item -ItemType Directory -Path (Join-Path $out.FullName ("stage-$t-"+[guid]::NewGuid().ToString('N'))) -Force
        $stages.Add($stage.FullName)

        $appExe = Join-Path $stage.FullName '浮点.exe'
        & ./src/Build.ps1 -Arch $t -OutFile $appExe
        if ($t -eq 'x64') {
            Copy-Item -LiteralPath $appExe -Destination 'src/浮点.exe' -Force
        }

        Copy-Item src/FloatingPoint.ico,README.md -Destination $stage.FullName -Force
        Copy-Item src/lib/Notices.txt "$($stage.FullName)/Library-Notices.txt" -Force
        Copy-Item src/web/dist/notices.txt "$($stage.FullName)/Web-Notices.txt" -Force

        $nativeDst = New-Item -ItemType Directory -Path (Join-Path $stage.FullName 'native') -Force
        Copy-Item src/native/LICENSE.txt,src/native/NOTICE.txt -Destination $nativeDst.FullName -Force
        if ($t -eq 'x64') {
            Copy-Item src/native/WebView2Loader.dll -Destination $nativeDst.FullName -Force
            Copy-Item src/native/Pinyin -Destination $nativeDst.FullName -Recurse -Force
        } else {
            Copy-Item src/native-arm64/WebView2Loader.dll -Destination $nativeDst.FullName -Force
            Assert-PeMachine (Join-Path $nativeDst.FullName 'WebView2Loader.dll') 0xAA64 'staged arm64 WebView2Loader.dll'
        }

        $zip = "dist/FloatingPoint-win-$t.zip"
        if (Test-Path $zip) { Remove-Item -LiteralPath $zip -Force }
        Compress-Archive "$($stage.FullName)/*" $zip -Force

        $setup = "dist/FloatingPoint-Setup-win-$t.exe"
        $installerPlatform = if ($t -eq 'arm64') { 'anycpu' } else { 'x64' }
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /codepage:65001 /t:winexe "/platform:$installerPlatform" /win32icon:src/FloatingPoint.ico /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll "/resource:$zip,app.zip" "/out:$setup" Installer.cs
        if($LASTEXITCODE){throw "Installer build failed ($t)"}

        $proc = Start-Process -FilePath (Resolve-Path $setup).Path -ArgumentList '--verify' -Wait -PassThru -WindowStyle Hidden
        if($proc.ExitCode){throw "Installer verification failed ($t)"}

        $artifacts.Add($setup)
        $artifacts.Add($zip)
    }

    # Remove legacy single-arch filename if present from an older local build
    if (Test-Path 'dist/FloatingPoint-Setup.exe') { Remove-Item -LiteralPath 'dist/FloatingPoint-Setup.exe' -Force }

    Get-FileHash $artifacts | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } | Set-Content dist/SHA256SUMS.txt -Encoding ascii
} finally {
    foreach ($s in $stages) {
        if ($s -and (Test-Path $s)) { Remove-Item -LiteralPath $s -Recurse -Force -ErrorAction SilentlyContinue }
    }
    Pop-Location
}