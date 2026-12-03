# Builds dist\DCS-Shader-Cache-Cleaner.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$obj  = Join-Path $root 'obj'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $obj, $dist | Out-Null

$src = Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
            '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
            '/r:System.Windows.Forms.dll', '/r:System.Management.dll')

# Stage 1: build once to let the app draw its own icon
& $csc @common "/out:$obj\stage1.exe" @src
if ($LASTEXITCODE) { throw "Compile failed (stage 1)" }
Start-Process "$obj\stage1.exe" -ArgumentList '--write-icon', "`"$obj\app.ico`"" -Wait

# Stage 2: final exe with icon and manifest
$exe = Join-Path $dist 'DCS-Shader-Cache-Cleaner.exe'
& $csc @common "/win32icon:$obj\app.ico" "/win32manifest:$root\src\app.manifest" "/out:$exe" @src
if ($LASTEXITCODE) { throw "Compile failed" }
Write-Host "Built $exe"
