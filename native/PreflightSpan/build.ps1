# Builds PreflightSpan.dll (x64, static CRT) into src\Resources, where Preflight embeds it.
# Needs Visual Studio with the "Desktop development with C++" workload.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$out = Join-Path $here '..\..\src\Resources'
New-Item -ItemType Directory -Force $out | Out-Null
$out = (Resolve-Path $out).Path

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (Test-Path $vswhere) {
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'Visual Studio C++ tools not found.' }
    $vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
    $env:Path = (Split-Path $vswhere) + ';' + $env:Path   # vcvars64.bat looks for vswhere.exe on PATH
} else {
    # Some installs have no vswhere.exe: look for vcvars64.bat itself (its "vswhere not recognized" line is harmless).
    $vcvars = Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio", "${env:ProgramFiles(x86)}\Microsoft Visual Studio" -Recurse -Filter vcvars64.bat -Depth 6 -ErrorAction SilentlyContinue |
              Select-Object -First 1 -ExpandProperty FullName
    if (-not $vcvars) { throw 'Visual Studio C++ tools not found.' }
}

$obj = Join-Path $env:TEMP 'preflight-span-build'
New-Item -ItemType Directory -Force $obj | Out-Null
$cmd = "`"$vcvars`" >nul && cl /nologo /O2 /MT /W4 /EHsc /GS /guard:cf /DUNICODE /D_UNICODE /LD `"$here\PreflightSpan.cpp`" /Fo`"$obj\\`" " +
       "/link /DEF:`"$here\PreflightSpan.def`" /OUT:`"$obj\version.dll`" /IMPLIB:`"$obj\PreflightSpan.lib`" /PDB:`"$obj\PreflightSpan.pdb`" /DEBUG /OPT:REF /OPT:ICF user32.lib"
cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
Copy-Item "$obj\version.dll" "$out\PreflightSpan.dll" -Force
Get-Item "$out\PreflightSpan.dll" | Select-Object FullName, Length
