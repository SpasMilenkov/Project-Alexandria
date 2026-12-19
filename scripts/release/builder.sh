#!/usr/bin/env bash
# Builds the native Builder the same way CI does and packages it into dist/.
#
#   scripts/release/builder.sh             # alexandria-builder-<version>-test.<commit>-linux-x64, a test build
#   scripts/release/builder.sh --release   # alexandria-builder-<version>-linux-x64, needs a clean checkout
#
# dist/ ends up with the archive, release-manifest.json and SHA256SUMS covering both. CI runs this
# script too, so a build that passes here passes there, apart from the glibc floor: the binary
# needs at least the glibc of the machine that built it.
set -euo pipefail

cd "$(dirname "$0")/../.."

release=false
for arg in "$@"; do
  case "$arg" in
    --release) release=true ;;
    *)
      echo "Unknown option: $arg (use --release)" >&2
      exit 1
      ;;
  esac
done

step() { printf '\n== %s\n' "$*"; }
fail() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

step "Checking the toolchain"
if [[ "$(uname -m)" != "x86_64" ]]; then
  fail "release builds are x86-64 only, this machine is $(uname -m)"
fi
command -v dotnet > /dev/null || fail "the .NET SDK is not installed"
# gcc links the native executable, as on the maintainer's machine, so CI needs no clang.
command -v gcc > /dev/null || fail "gcc is not installed; it links the native executable"
echo ".NET SDK $(dotnet --version), $(gcc --version | head -n 1)"

version="$(tr -d '[:space:]' < VERSION)"
if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  fail "VERSION holds '$version', not major.minor.patch"
fi

commit="$(git rev-parse HEAD)"
suffix=""
if [[ "$release" == true ]]; then
  if [[ -n "$(git status --porcelain)" ]]; then
    fail "a release needs a clean checkout; commit or stash first"
  fi
  label="$version"
else
  suffix="test.$(git rev-parse --short=7 HEAD)"
  if [[ -n "$(git status --porcelain)" ]]; then
    suffix="$suffix.dirty"
  fi
  label="$version-$suffix"
fi
archive="alexandria-builder-$label-linux-x64"
echo "Building $archive from $commit"

step "Publishing the native executable"
publish=dist/publish
rm -rf -- "$publish"
# Builder.csproj marks any build without a commit as -dev, so a release passes the commit and no
# suffix, and a test build passes both.
properties=(-p:CppCompilerAndLinker=gcc "-p:AlexandriaSourceCommit=$commit")
if [[ -n "$suffix" ]]; then
  properties+=("-p:VersionSuffix=$suffix")
fi
dotnet publish Builder/Builder.csproj -c Release -r linux-x64 "${properties[@]}" -o "$publish"

step "Checking the executable"
binary="$publish/Builder"
if [[ "$(head -c 4 "$binary" | od -An -tx1 | tr -d ' \n')" != "7f454c46" ]]; then
  fail "$binary is not a native executable"
fi
if ldd "$binary" | grep "not found"; then
  fail "the executable links against a library that is missing"
fi
reported="$("$binary" --version)"
if [[ "$reported" != "$label $commit" ]]; then
  fail "the executable reports '$reported', expected '$label $commit'"
fi
# Every tracked template has to ship, and nothing else, such as files left over in a local checkout.
if ! diff <(git ls-files Builder/Templates | sed 's#^Builder/Templates/##' | sort) \
  <(cd "$publish/Templates" && find . -type f | sed 's#^\./##' | sort); then
  fail "the published templates differ from the tracked files in Builder/Templates"
fi
echo "Builder $reported with $(git ls-files Builder/Templates | wc -l) templates"

step "Packaging into dist/"
staging="dist/$archive"
rm -rf -- "$staging" "dist/$archive.tar.gz"
mkdir -p "$staging"
cp "$binary" "$staging/"
cp -a "$publish/Templates" "$staging/"
# The source this Builder installs from when it updates an installation. A test build also takes
# uncommitted work, but never the untracked database dumps in backups/ or the old settings with their
# passwords that the Builder keeps in recovery/.
mkdir "$staging/Source"
git ls-files -z --cached --others --exclude-standard -- . ':!backups' ':!recovery' |
  while IFS= read -r -d '' file; do
    if [[ -e "$file" ]]; then printf '%s\0' "$file"; fi
  done |
  xargs -0 cp --parents --preserve=mode,timestamps -t "$staging/Source"
if [[ "$release" == true ]] && ! diff <(git ls-files | LC_ALL=C sort) \
  <(cd "$staging/Source" && find . -type f | sed 's#^\./##' | LC_ALL=C sort); then
  fail "the packaged source differs from the tracked files"
fi
echo "Source with $(find "$staging/Source" -type f | wc -l) files"
sed "s/<version>/$version/g" scripts/release/builder-archive-readme.md > "$staging/README.md"
printf '%s\n' "$label" > "$staging/VERSION"
# Owned by root in the archive: extracting as root restores the recorded owner, and the builder's
# own uid would be some unrelated account on the user's machine.
tar --owner=0 --group=0 --numeric-owner -C dist -czf "dist/$archive.tar.gz" "$archive"

# What a later update reads to know which version is on offer. Published images will add their
# digests to the empty list. A test build has no page with its changes.
notes=""
if [[ "$release" == true ]]; then
  notes="https://github.com/SpasMilenkov/Project-Alexandria/releases/tag/v$version"
fi
sha="$(sha256sum "dist/$archive.tar.gz" | cut -d ' ' -f 1)"
printf '{\n  "version": "%s",\n  "commit": "%s",\n  "notes": "%s",\n  "builder": {\n    "file": "%s",\n    "sha256": "%s"\n  },\n  "images": []\n}\n' \
  "$label" "$commit" "$notes" "$archive.tar.gz" "$sha" > dist/release-manifest.json
(cd dist && sha256sum "$archive.tar.gz" release-manifest.json > SHA256SUMS)

glibc="$(getconf GNU_LIBC_VERSION | cut -d ' ' -f 2)"
echo "dist/$archive.tar.gz (needs glibc $glibc or newer)"
echo "dist/release-manifest.json"
echo "dist/SHA256SUMS"

if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
  echo "archive=$archive" >> "$GITHUB_OUTPUT"
  echo "version=$version" >> "$GITHUB_OUTPUT"
fi
