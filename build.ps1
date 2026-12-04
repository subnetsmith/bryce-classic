# Builds dist\BryceSetup.exe and dist\BryceScale.exe with the C# compiler that ships in Windows (.NET Framework 4).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$csc32 = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$csc64 = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll'

# x86: Bryce 4's serial checker on the disc is a 32-bit DLL
& $csc32 /nologo /optimize+ /platform:x86 /target:winexe "/out:$dist\BryceSetup.exe" @refs /r:Microsoft.CSharp.dll "$root\setup\BryceSetup.cs" "$root\setup\BryceWindow.cs" "$root\shared\Look.cs"
if ($LASTEXITCODE) { throw 'BryceSetup did not compile' }
& $csc64 /nologo /optimize+ /target:winexe "/out:$dist\BryceScale.exe" @refs "$root\scaler\BryceScale.cs" "$root\shared\Look.cs"
if ($LASTEXITCODE) { throw 'BryceScale did not compile' }

$t = Start-Process "$dist\BryceScale.exe" -ArgumentList '--selftest' -Wait -PassThru
if ($t.ExitCode) { throw 'BryceScale self-test failed' }
"Built: $dist"
