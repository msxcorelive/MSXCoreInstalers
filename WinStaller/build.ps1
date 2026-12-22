param(
    [ValidateSet("auto", "amd64", "x86", "modern-amd64")]
    [string]$Arch = "auto",
    [string]$ImagePath = "",
    [switch]$CoreOnly,
    [switch]$AsInvoker
)

$ErrorActionPreference = "Stop"

$Here = $PSScriptRoot
$RepoRoot = Split-Path -Parent $Here
$BuildDir = Join-Path $Here "build"
$DistDir = Join-Path $Here "dist"
$IconPath = Join-Path $Here "app.ico"
$Csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"

# The variant selects the default official USB image and the output name.
# Variants: amd64 (MSXCore), x86 (MSXCore_x86), modern-amd64 (MSXCore_Modern).
# When an explicit image path is given, infer it from the file name if possible.
$Arch = $Arch.ToLowerInvariant()
if ($Arch -eq "auto") {
    if ($ImagePath -match "(?i)modern") { $Arch = "modern-amd64" }
    elseif ($ImagePath -match "(?i)x86") { $Arch = "x86" }
    else { $Arch = "amd64" }
}
switch ($Arch) {
    "modern-amd64" {
        $ImageFileName = "msxcore-modern-amd64.img"
        $ImageDefine = "MSX_PRODUCT_MODERN"
    }
    "x86" {
        $ImageFileName = "msxcore-live-x86.img"
        $ImageDefine = "MSX_IMAGE_X86"
    }
    default {
        $ImageFileName = "msxcore-live-amd64.img"
        $ImageDefine = "MSX_IMAGE_AMD64"
    }
}
if (-not (Test-Path $Csc)) {
    throw "C# compiler not found: $Csc"
}
if (-not (Test-Path -LiteralPath $IconPath)) {
    throw "Application icon not found: $IconPath"
}

$assets = @(
    @{ Path = (Join-Path $RepoRoot "assets\msxmedia\README.TXT"); Name = "MSXMEDIA_README.TXT" },
    @{ Path = (Join-Path $RepoRoot "assets\msxmedia\LEEME.TXT"); Name = "MSXMEDIA_LEEME.TXT" },
    @{ Path = (Join-Path $RepoRoot "assets\sysbios\README.txt"); Name = "SYSBIOS_README.txt" },
    @{ Path = (Join-Path $RepoRoot "assets\sysbios\machines\RainBIOS_MSX1.xml"); Name = "RainBIOS_MSX1.xml" },
    @{ Path = (Join-Path $RepoRoot "assets\sysbios\systemroms\rainbios_msx1.rom"); Name = "rainbios_msx1.rom" },
    @{ Path = (Join-Path $RepoRoot "assets\licenses\RainBIOS-LICENSES.txt"); Name = "RainBIOS-LICENSES.txt" }
)
foreach ($a in $assets) {
    if (-not (Test-Path -LiteralPath $a.Path)) {
        throw "Missing asset: $($a.Path)"
    }
}

New-Item -ItemType Directory -Force -Path $BuildDir | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

$coreName = if ($AsInvoker) { "MSXCore-WinStaller-$Arch.dev.core.exe" } else { "MSXCore-WinStaller-$Arch.core.exe" }
$coreExe = Join-Path $BuildDir $coreName
$sources = @(Get-ChildItem -Path (Join-Path $Here "src") -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw "No source files found in $Here\src" }

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/debug-",
    ("/define:" + $ImageDefine),
    ("/out:" + $coreExe),
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Drawing.dll",
    "/r:System.Management.dll",
    ("/win32icon:" + $IconPath)
)
if (-not $AsInvoker) {
    $cscArgs += ("/win32manifest:" + (Join-Path $Here "app.manifest"))
}
foreach ($a in $assets) {
    $cscArgs += ("/resource:" + $a.Path + "," + $a.Name)
}
foreach ($s in $sources) { $cscArgs += $s }

Write-Host "Compiling C# sources..."
& $Csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}
Write-Host "Core executable: $coreExe ($((Get-Item $coreExe).Length) bytes)"

if ($CoreOnly) {
    Write-Host "CoreOnly build done (no embedded image appended)."
    exit 0
}

if (-not $ImagePath) {
    $candidates = @(
        (Join-Path $RepoRoot $ImageFileName),
        (Join-Path (Split-Path -Parent $RepoRoot) ("MSXCore_Artefactos\" + $ImageFileName))
    )
    if ($Arch -eq "modern-amd64") {
        $candidates += (Join-Path (Split-Path -Parent $RepoRoot) "MSXCore_Modern\msxcore-modern-amd64.img")
        $candidates += (Join-Path (Split-Path -Parent $RepoRoot) "MSXCore_Modern\download\msxcore-modern-amd64.img")
    }
    foreach ($c in $candidates) {
        if (Test-Path -LiteralPath $c) { $ImagePath = $c; break }
    }
}
if (-not $ImagePath -or -not (Test-Path -LiteralPath $ImagePath)) {
    throw ("Base image for {0} not found ({1}). Pass -ImagePath <path>" -f $Arch, $ImageFileName)
}
$ImagePath = (Resolve-Path -LiteralPath $ImagePath).Path
$imageInfo = Get-Item -LiteralPath $ImagePath
$imageLength = [long]$imageInfo.Length

# Basic layout sanity check of the image before embedding it.
$mbr = New-Object byte[] 512
$fs = [System.IO.File]::OpenRead($ImagePath)
try {
    $read = $fs.Read($mbr, 0, 512)
    if ($read -ne 512) { throw "Image is too small" }
} finally {
    $fs.Close()
}
if ($mbr[510] -ne 0x55 -or $mbr[511] -ne 0xAA) { throw "Image MBR signature (55 AA) not found" }
$entryOffset = 446 + 2 * 16
if ($mbr[$entryOffset + 4] -ne 0x0C) { throw ("Image partition 3 is not FAT32 LBA (0x0C): 0x{0:X2}" -f $mbr[$entryOffset + 4]) }
$startLba = [BitConverter]::ToUInt32($mbr, $entryOffset + 8)
$sectorCount = [BitConverter]::ToUInt32($mbr, $entryOffset + 12)
if ($startLba -lt 1 -or $sectorCount -eq 0) { throw "Invalid partition 3 geometry in image MBR" }
$sliceLength = [long]$startLba * 512L
if ($sliceLength -ge $imageLength) { throw "ISO/EFI slice does not fit before the end of the image" }
$endBytes = ([long]$startLba + [long]$sectorCount) * 512L
if ($endBytes -ne $imageLength) {
    Write-Host ("Note: image length {0} differs from partition 3 end {1}" -f $imageLength, $endBytes)
}
Write-Host ("Image layout ({0}): ISO/EFI slice {1} bytes ({2:N1} MiB) + base MSXMEDIA from MBR {3} MiB (rebuilt at install time)" -f $Arch, $sliceLength, ($sliceLength / 1MB), ([long]$sectorCount * 512L / 1MB))

Write-Host "Hashing embedded ISO/EFI slice: $sliceLength bytes..."
$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $fs = [System.IO.File]::OpenRead($ImagePath)
    try {
        $hashBuf = New-Object byte[] 4194304
        $remaining = $sliceLength
        while ($remaining -gt 0) {
            $want = [int][Math]::Min([long]$hashBuf.Length, $remaining)
            $n = $fs.Read($hashBuf, 0, $want)
            if ($n -le 0) { throw "Unexpected end of image while hashing" }
            [void]$sha.TransformBlock($hashBuf, 0, $n, $hashBuf, 0)
            $remaining -= $n
        }
        [void]$sha.TransformFinalBlock((New-Object byte[] 0), 0, 0)
        $hashBytes = $sha.Hash
    } finally {
        $fs.Close()
    }
} finally {
    $sha.Dispose()
}
$hashHex = ([System.BitConverter]::ToString($hashBytes)).Replace("-", "").ToLowerInvariant()
Write-Host "ISO/EFI slice SHA-256: $hashHex"

$finalExe = if ($AsInvoker) {
    Join-Path $BuildDir ("MSXCore-WinStaller-" + $Arch + ".dev.exe")
} else {
    Join-Path $DistDir ("MSXCore-WinStaller-" + $Arch + ".exe")
}
$coreBytes = [System.IO.File]::ReadAllBytes($coreExe)
$out = [System.IO.File]::Open($finalExe, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
try {
    $out.Write($coreBytes, 0, $coreBytes.Length)
    $inStream = [System.IO.File]::OpenRead($ImagePath)
    try {
        $copyBuf = New-Object byte[] 4194304
        $remaining = $sliceLength
        while ($remaining -gt 0) {
            $want = [int][Math]::Min([long]$copyBuf.Length, $remaining)
            $n = $inStream.Read($copyBuf, 0, $want)
            if ($n -le 0) { throw "Unexpected end of image while copying" }
            $out.Write($copyBuf, 0, $n)
            $remaining -= $n
        }
    } finally {
        $inStream.Close()
    }

    # Footer (64 bytes): magic(16) + imageOffset(u64) + imageSize(u64) + sha256(32)
    $footer = New-Object byte[] 64
    [byte[]]$magic = 0x4D,0x53,0x58,0x43,0x4F,0x52,0x45,0x2D,0x49,0x4D,0x47,0x2D,0x56,0x31,0,0
    [Array]::Copy($magic, 0, $footer, 0, $magic.Length)
    [BitConverter]::GetBytes([long]$coreBytes.Length).CopyTo($footer, 16)
    [BitConverter]::GetBytes([long]$sliceLength).CopyTo($footer, 24)
    [Array]::Copy($hashBytes, 0, $footer, 32, 32)
    $out.Write($footer, 0, $footer.Length)
    $out.Flush()
} finally {
    $out.Close()
}

$finalInfo = Get-Item -LiteralPath $finalExe
Write-Host "Built: $finalExe"
Write-Host ("Size : {0} bytes (core {1} + ISO/EFI slice {2} + footer 64)" -f $finalInfo.Length, $coreBytes.Length, $sliceLength)

# Sidecar checksum in the same format used for the official .img files.
$finalHash = (Get-FileHash -LiteralPath $finalExe -Algorithm SHA256).Hash.ToLowerInvariant()
$shaPath = $finalExe + ".sha256"
[System.IO.File]::WriteAllText($shaPath, $finalHash + "  " + $finalInfo.Name + "`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Host "SHA-256: $finalHash"
Write-Host "Checksum: $shaPath"
