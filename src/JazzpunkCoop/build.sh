#!/bin/sh
# Build with the .NET SDK's Roslyn against the game's own net35 Mono DLLs (no targeting pack needed).
# usage: sh build.sh <game windows dir> [csc.dll path]
G=${1:-../../test-install/windows}; M=$G/jazzpunk_Data/Managed
CSC=${2:-"C:/Program Files/dotnet/sdk/10.0.300/Roslyn/bincore/csc.dll"}
mkdir -p out
dotnet "$CSC" -nologo -noconfig -deterministic+ -nostdlib+ -target:library -langversion:7.3 -optimize+ -out:out/JazzpunkCoop.dll \
  -r:"$M/mscorlib.dll" -r:"$M/System.dll" -r:"$M/System.Core.dll" -r:"$M/UnityEngine.dll" -r:"$M/Assembly-CSharp.dll" -r:"$M/Assembly-CSharp-firstpass.dll" \
  -r:"$G/BepInEx/core/BepInEx.dll" -r:"$G/BepInEx/core/0Harmony.dll" *.cs
