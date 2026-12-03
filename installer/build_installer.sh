#!/bin/sh
# Builds JazzpunkCoopInstaller.exe (.NET Framework 4.8, WinForms) with the .NET SDK's Roslyn.
# Embeds: BepInEx 5.4.21 x86 zip (hash-checked), build/JazzpunkCoop.dll, BepInEx's MIT license.
set -e
H=$(cd "$(dirname "$0")" && pwd)
ZIP=${BEPINEX_ZIP:-$H/../downloads/bepinex-5.4.21/BepInEx_x86_5.4.21.0.zip}
WANT=f89f3f6b97e8f486ec8eeea489415d058233240fd6de79b3cbdd90e601fa6bbf
GOT=$(sha256sum "$ZIP" | cut -d' ' -f1)
[ "$GOT" = "$WANT" ] || { echo "BepInEx zip hash mismatch: $GOT"; exit 1; }
REF="C:/Program Files (x86)/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8"
CSC=${CSC:-"C:/Program Files/dotnet/sdk/10.0.300/Roslyn/bincore/csc.dll"}
mkdir -p "$H/out"
dotnet "$CSC" -nologo -noconfig -deterministic+ -nostdlib+ -target:winexe -platform:anycpu -optimize+ -langversion:7.3 \
  -out:"$H/out/JazzpunkCoopInstaller.exe" \
  -r:"$REF/mscorlib.dll" -r:"$REF/System.dll" -r:"$REF/System.Core.dll" -r:"$REF/System.Drawing.dll" \
  -r:"$REF/System.Windows.Forms.dll" -r:"$REF/System.IO.Compression.dll" -r:"$REF/System.IO.Compression.FileSystem.dll" \
  -resource:"$ZIP",BepInEx_x86_5.4.21.0.zip \
  -resource:"$H/../build/JazzpunkCoop.dll",JazzpunkCoop.dll \
  -resource:"$H/assets/BepInEx-LICENSE.txt",BepInEx-LICENSE.txt \
  -win32manifest:"$H/app.manifest" \
  "$H/Installer.cs"
sha256sum "$H/out/JazzpunkCoopInstaller.exe"
