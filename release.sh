#!/bin/zsh
# Builds the files for a release into dist/release/: an installer and a ZIP (portable) for
# x64 and ARM64, plus checksums. Publishes nothing. Needs makensis: brew install makensis
set -e
cd "${0:A:h}"
export LC_ALL=en_US.UTF-8   # makensis crashes without a UTF-8 locale
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet=$(command -v dotnet || echo ~/.dotnet/dotnet)
VERSION=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' src/Gklets.csproj)
OUT=$PWD/dist/release
TMP=$(mktemp -d)   # not dist/: only what this build makes gets into the installer
trap 'rm -rf "$TMP"' EXIT
rm -rf "$OUT"; mkdir -p "$OUT"

./test.sh | tail -1 | grep "All tests passed" || { echo "❌ Tests failed: ./test.sh"; exit 1; }
for arch in x64 arm64; do
  echo "▸ Building Gklets $VERSION for $arch"
  "$dotnet" publish src/Gklets.csproj -c Release -r win-$arch --self-contained -o "$TMP/$arch/Gklets" -v quiet
done
for arch in x64 arm64; do
  (cd "$TMP/$arch" && zip -rqX "$OUT/Gklets-$VERSION-$arch.zip" Gklets -x '*.pdb') &
  makensis -V2 -WX -DVERSION=$VERSION -DARCH=$arch "-DSOURCE=$TMP/$arch/Gklets" "-DOUT=$OUT/Gklets-Setup-$VERSION-$arch.exe" setup.nsi &
done
wait
cd "$OUT"
[[ $(print -l * | wc -l) -eq 4 ]] || { echo "❌ Not all files were built"; exit 1; }
shasum -a 256 * > SHA256SUMS.txt
ls -lh | awk 'NR > 1 { print "  " $5 "  " $9 }'
