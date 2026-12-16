#!/bin/sh
# SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
# SPDX-License-Identifier: GPL-3.0-or-later
set -eu

here=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
repo=$(dirname -- "$here")

version=$(sed -n 's/.*<VersionPrefix[^>]*>\([^<]*\)<\/VersionPrefix>.*/\1/p' "$repo/Directory.Build.props" | head -1)
[ -n "$version" ] || { echo "VersionPrefix not found in Directory.Build.props" >&2; exit 1; }

core="$repo/build-dependencies/core"
[ -f "$core/src/Core/Core.csproj" ] || {
    echo "Core is missing: run tools/scripts/binaries/core-dependency.scs" >&2
    exit 1
}

command -v dotnet >/dev/null 2>&1 || { echo "dotnet is missing" >&2; exit 1; }
command -v dpkg-deb >/dev/null 2>&1 || { echo "dpkg-deb is missing (install dpkg-dev)" >&2; exit 1; }

export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
pkg="$stage/pkg"
mkdir -p "$pkg/DEBIAN" "$pkg/usr/lib/greetings" "$pkg/usr/bin" \
    "$pkg/usr/share/bitcrafts/greetings" "$pkg/usr/share/doc/greetings" \
    "$pkg/usr/share/man/man1" \
    "$pkg/etc/bitcrafts/greetings" "$pkg/usr/share/bitcrafts/greetings/presets" \
    "$pkg/usr/share/polkit-1/rules.d" "$pkg/usr/lib/systemd/system" \
    "$pkg/usr/share/lintian/overrides" "$pkg/etc/pam.d"

dotnet publish "$repo/src/Greetings.App/Greetings.App.csproj" \
    -c Release -r linux-x64 -p:DebugType=none -o "$pkg/usr/lib/greetings"

dotnet publish "$repo/src/Greetings.Daemon/Greetings.Daemon.csproj" \
    -c Release -r linux-x64 -p:DebugType=none -o "$pkg/usr/lib/greetings"

find "$pkg/usr/lib/greetings" -type f \( -name '*.dbg' -o -name '*.pdb' -o -name '*.xml' \) -delete
if command -v strip >/dev/null 2>&1; then
    strip --strip-unneeded "$pkg/usr/lib/greetings/libSkiaSharp.so" "$pkg/usr/lib/greetings/libHarfBuzzSharp.so" 2>/dev/null || true
fi

ln -s ../lib/greetings/greetings "$pkg/usr/bin/greetings"

cp "$repo/src/Greetings.App/Assets/background.png" "$repo/src/Greetings.App/Assets/logo.png" \
    "$repo/src/Greetings.App/Assets/workstation-logo.png" "$pkg/usr/share/bitcrafts/greetings/"
cp "$repo/packaging/systemd/greetingsd.service" "$pkg/usr/lib/systemd/system/"
cp "$repo/packaging/systemd/greetings-console.service" "$pkg/usr/lib/systemd/system/"
cp "$repo/packaging/polkit/50-greetings.rules" "$pkg/usr/share/polkit-1/rules.d/"
cp "$repo/packaging/presets/workstation.json" "$repo/packaging/presets/server.json" \
    "$pkg/usr/share/bitcrafts/greetings/presets/"
cp "$repo/packaging/pam.d/greetings" "$pkg/etc/pam.d/greetings"

cat > "$pkg/etc/bitcrafts/greetings/config.json" <<'EOF'
{
  "title": "Welcome",
  "backgroundPath": "/usr/share/bitcrafts/greetings/background.png",
  "logoPath": "/usr/share/bitcrafts/greetings/logo.png",
  "accentColor": "#10B981",
  "textColor": "#E6F1EC",
  "footer": "Workstation Edition - DEBIAN · SYSTEMD · WAYLAND · GNOME",
  "badgePath": "/usr/share/bitcrafts/greetings/workstation-logo.png"
}
EOF

cp "$repo/NOTICE" "$repo/THIRD-PARTY" "$repo/SECURITY.md" "$pkg/usr/share/doc/greetings/"
cp "$repo"/LICENSES/*.txt "$pkg/usr/share/doc/greetings/"
cp "$repo/packaging/debian/copyright" "$pkg/usr/share/doc/greetings/copyright"
gzip -9 -n -c "$repo/packaging/debian/greetings.1" > "$pkg/usr/share/man/man1/greetings.1.gz"

installed_size=$(find "$pkg" \( -type f -o -type l \) -printf '%s\n' | awk '{ total += $1 } END { print int((total + 1023) / 1024) }')
cat > "$pkg/DEBIAN/control" <<EOF
Package: greetings
Version: $version-1
Architecture: amd64
Maintainer: Younes Benmoussa <younes.benmoussa@bit-crafts.com>
Installed-Size: $installed_size
Depends: libc6, libpam0g, libpam-modules, libpam-gnome-keyring, gnome-session, libdrm2, libinput10, acl, libfontconfig1, libfreetype6, libegl1, libglib2.0-0t64, libxkbcommon0, systemd, adduser
Suggests: gdm3
Section: admin
Priority: optional
Homepage: https://github.com/benmoussa-younes/greetings
Description: graphical login manager for Debian with a Greetings daemon
 Greetings is a small login manager: a full-screen Avalonia greeter drawn
 directly on DRM/KMS, and a root daemon that owns the greeter terminal,
 authenticates through PAM and starts the GNOME session on its own terminal.
 .
 The greeter is unprivileged and never elevates: the daemon passes it the
 card, the input devices and the terminal, the typed value travels only over a
 private root-owned socket to PAM, and the session runs as the account.
 .
 The binaries require an x86-64-v3 processor (Haswell, 2013 or later).
 .
 The package installs the greetings user, the daemon unit, the PAM service and
 it disables gdm.service. GDM stays installed and remains the fallback.
EOF

sed '/^#DEBHELPER#$/d' "$repo/packaging/debian/greetings.postinst" > "$pkg/DEBIAN/postinst"
sed '/^#DEBHELPER#$/d' "$repo/packaging/debian/greetings.postrm" > "$pkg/DEBIAN/postrm"
sed '/^#DEBHELPER#$/d' "$repo/packaging/debian/greetings.prerm" > "$pkg/DEBIAN/prerm"
chmod 0755 "$pkg/DEBIAN/postinst" "$pkg/DEBIAN/postrm" "$pkg/DEBIAN/prerm"
cat > "$pkg/DEBIAN/conffiles" <<'EOF'
/etc/bitcrafts/greetings/config.json
/etc/pam.d/greetings
EOF
cp "$repo/packaging/debian/greetings.lintian-overrides" "$pkg/usr/share/lintian/overrides/greetings"
gzip -9 -n -c "$repo/packaging/debian/changelog" > "$pkg/usr/share/doc/greetings/changelog.Debian.gz"

find "$pkg" -type d -exec chmod 0755 {} +
find "$pkg" -type f -exec chmod 0644 {} +
chmod 0755 "$pkg/usr/lib/greetings/greetings" "$pkg/usr/lib/greetings/greetingsd"
chmod 0755 "$pkg/DEBIAN/postinst" "$pkg/DEBIAN/postrm" "$pkg/DEBIAN/prerm"

(
    cd "$pkg"
    find usr etc -type f -print0 | sort -z | xargs -0 md5sum > DEBIAN/md5sums
)

if [ -z "${SOURCE_DATE_EPOCH:-}" ]; then
    changelog_date=$(sed -n 's/^ -- .*  //p' "$repo/packaging/debian/changelog" | head -1)
    SOURCE_DATE_EPOCH=$(date -u -d "$changelog_date" +%s 2>/dev/null || date +%s)
fi
export SOURCE_DATE_EPOCH
find "$pkg" -exec touch -h -d "@$SOURCE_DATE_EPOCH" {} +

mkdir -p "$repo/artifacts"
deb="$repo/artifacts/greetings_${version}-1_amd64.deb"
rm -f "$deb"
dpkg-deb --build --root-owner-group "$pkg" "$deb"
echo "Built $deb"
