$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$out = (Resolve-Path (Join-Path $here '..\..\src\Resources')).Path
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ tools not found.' }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$obj = Join-Path $env:TEMP 'preflight-gain-build'
New-Item -ItemType Directory -Force $obj | Out-Null
$cmd = "`"$vcvars`" >nul && cl /nologo /std:c++17 /O2 /Zi /Fd`"$obj\GainCompiler.pdb`" /MT /W4 /EHsc /GS /guard:cf /DUNICODE /D_UNICODE /LD `"$here\PreflightGain.cpp`" /Fo`"$obj\\`" /link /DEF:`"$here\PreflightGain.def`" /OUT:`"$obj\PreflightGain.dll`" /IMPLIB:`"$obj\PreflightGain.lib`" /PDB:`"$obj\PreflightGain.pdb`" /DEBUG /OPT:REF /OPT:ICF dxguid.lib user32.lib"
cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw 'Native gain build failed.' }
Copy-Item "$obj\PreflightGain.dll" "$out\PreflightGain.dll" -Force
$cmd = "`"$vcvars`" >nul && cl /nologo /std:c++17 /O2 /MT /W4 /EHsc /DUNICODE /D_UNICODE `"$here\Tests.cpp`" /Fo`"$obj\Tests.obj`" /link /OUT:`"$obj\GainTests.exe`" dxguid.lib user32.lib"
cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw 'Native gain tests failed to build.' }
& "$obj\GainTests.exe"
if ($LASTEXITCODE -ne 0) { throw 'Native gain tests failed.' }
$cmd = "`"$vcvars`" >nul && cl /nologo /std:c++17 /O2 /MT /W4 /EHsc /DUNICODE /D_UNICODE `"$here\Probe.cpp`" /Fo`"$obj\Probe.obj`" /link /OUT:`"$obj\SnowRunner.exe`" dxguid.lib user32.lib dbghelp.lib"
cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw 'Native report probe failed to build.' }
$probeIni = Join-Path $obj 'preflight-gain.ini'
$probeReport = Join-Path $obj 'probe-report.json'
$probeSession = [Guid]::NewGuid().ToString('N')
$probeHash = (Get-FileHash (Join-Path $obj 'SnowRunner.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
try {
    $ini = "[PreflightGain]`r`nexe=SnowRunner.exe`r`nexe-hash=$probeHash`r`nwheel=346E:0004`r`nsession=$probeSession`r`npercent=100`r`nowner=$PID`r`nreport=$probeReport`r`n"
    [IO.File]::WriteAllText($probeIni, $ini, [Text.Encoding]::Unicode)
    & (Join-Path $obj 'SnowRunner.exe')
    if ($LASTEXITCODE -ne 0) { throw "Opt-in session probe failed (exit $LASTEXITCODE)." }
    $report = Get-Content -LiteralPath $probeReport -Raw | ConvertFrom-Json
    if ($report.Session -ne $probeSession -or $report.AppliedPercent -ne 100 -or $report.Devices -ne 0 -or $report.ActiveSamples -ne 0 -or $report.Samples -lt 1) { throw 'Invalid measurement probe report.' }
    Write-Output 'PASS opted-in measurement report: zero captured devices never counts as headroom.'
} finally {
    Remove-Item -LiteralPath $probeIni -ErrorAction SilentlyContinue
}
