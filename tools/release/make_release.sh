#!/usr/bin/env bash
# Makes the release zip (IMPLEMENTATION_PLAN P8): dist/Bomboo-<version>.zip with
#   Bomboo Control.exe   the operator's app, self-contained (no .NET needed)
#   BombooBridge.exe     the console bridge, self-contained
#   Bomboo-<version>.apk the Quest app, release build
#   firmware/            the bomb console's sketch and its conformance check (Bomboo Control uses them)
#   Bomboo guide.pdf     the README, rendered with its pictures
#   licences/            third-party licences (the EB Garamond font in the app)
# Usage (Git Bash, from anywhere; Unity closed, as it builds in batch mode):
#   tools/release/make_release.sh [version=1.0.0]
# Signing with your own key: set BOMBOO_KEYSTORE, BOMBOO_KEYSTORE_PASS, BOMBOO_KEY_PASS (README §8); else the debug key.
set -euo pipefail
REPO=$(cd "$(dirname "$0")/../.." && pwd)
VERSION=${1:-1.0.0}
UNITY=${UNITY:-"C:/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe"}
PYTHON=${PYTHON:-python}
NAME=Bomboo-$VERSION
OUT=$REPO/dist
STAGE=$OUT/$NAME
cd "$REPO"

step() { echo; echo "== $*"; }

step "Bridge tests"
dotnet test bridge -v q 2>&1 | tail -1

step "Quest app $VERSION (release build, a few minutes)"
APK=unity/Bomboo/Builds/$NAME.apk
rm -f "$APK"
BOMBOO_VERSION=$VERSION "$UNITY" -batchmode -nographics -projectPath unity/Bomboo -buildTarget Android \
  -executeMethod Bomboo.EditorTools.BuildTools.BuildReleaseApk -logFile "$OUT/unity-release.log" || true
[ -f "$APK" ] || { echo "The APK build failed: see $OUT/unity-release.log"; exit 1; }
grep "\[Bomboo\] Release" "$OUT/unity-release.log" | tail -1
# Unity writes the cleared keystore name as '{inproject}: ': put it back to empty, so the project shows no change.
sed -i "s/^  AndroidKeystoreName: '{inproject}: '/  AndroidKeystoreName: /" unity/Bomboo/ProjectSettings/ProjectSettings.asset

step "Laptop apps (self-contained)"
rm -rf "$STAGE" "$OUT/publish"; mkdir -p "$STAGE"
for p in BombooControl BombooBridge; do
  dotnet publish "bridge/$p" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true \
    -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none \
    -p:Version="$VERSION" -o "$OUT/publish/$p" -v q
done
cp "$OUT/publish/BombooControl/BombooControl.exe" "$STAGE/Bomboo Control.exe"
cp "$OUT/publish/BombooBridge/BombooBridge.exe" "$STAGE/BombooBridge.exe"
cp "$APK" "$STAGE/"

step "Firmware, guide and licences"
mkdir -p "$STAGE/firmware/BombooBomb" "$STAGE/licences"
cp firmware/BombooBomb/*.ino firmware/BombooBomb/*.h "$STAGE/firmware/BombooBomb/"
cp firmware/conformance.txt "$STAGE/firmware/"
cp unity/Bomboo/Assets/Bomboo/Art/Fonts/EBGaramond-OFL.txt "$STAGE/licences/"
"$PYTHON" tools/docs-pdf/build_pdf.py --guide README.md --out "$STAGE/Bomboo guide.pdf"

step "Zip"
rm -f "$OUT/$NAME.zip"
powershell -NoProfile -Command "Compress-Archive -Path '$(cygpath -w "$STAGE")' -DestinationPath '$(cygpath -w "$OUT/$NAME.zip")'"
rm -rf "$OUT/publish"
ls -la "$OUT/$NAME.zip"
(cd "$STAGE" && find . -type f | sort)
echo
echo "Done: dist/$NAME.zip. Attach it to a GitHub release named v$VERSION."
