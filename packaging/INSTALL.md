# Install on a test host

The package is built on a build host and installed on a separate Debian test
host. Nothing is installed on the build host.

## Build and copy

```sh
./packaging/build-deb.scs
scp artifacts/greetings_0.3.0-1_amd64.deb <user>@<test-host>:
```

`tools/scripts/binaries/deploy.scs --host <test-host>` does both and prints the
commands to run; it never installs anything itself.

## Install

On the test host, as root, never during a live session:

```sh
sudo apt-get install --reinstall ./greetings_0.3.0-1_amd64.deb
sudo systemctl restart greetingsd
```

`apt-get install --reinstall` resolves the dependencies (`libpam0g`,
`libdrm2`, `libinput10` and friends) on a stock Debian; `dpkg -i` works once
they are present. The package:

- creates the unprivileged `greetings` user and `/var/lib/greetings`;
- installs the binaries `greetings` and `greetingsd` under `/usr/lib/greetings`
  and the `/usr/bin/greetings` link;
- installs the default assets and `/etc/benmoussa/greetings/config.json`;
- installs the PAM service `/etc/pam.d/greetings`, the polkit rule
  `/usr/share/polkit-1/rules.d/50-greetings.rules`, the D-Bus system policy
  `/usr/share/dbus-1/system.d/org.gnome.DisplayManager.conf` and the unit
  `/usr/lib/systemd/system/greetingsd.service`;
- disables `gdm.service`, enables `greetingsd.service` and points
  `display-manager.service` at it.

## Configuration

The optional branding file is `/etc/benmoussa/greetings/config.json` (installed
as a conffile by the package); without it the embedded defaults are used, and a
malformed file is ignored. Colours are `accentColor` and `textColor` in hex RGB,
for example:

```json
{
  "title": "Welcome",
  "backgroundPath": "/usr/share/benmoussa/greetings/background.png",
  "logoPath": "/usr/share/benmoussa/greetings/logo.png",
  "accentColor": "#10B981",
  "textColor": "#E6F1EC"
}
```

`title`, `footer` and `badgePath` are also available. A missing background or
logo falls back to the embedded asset; an unreadable colour falls back to the
default.

The daemon claims tty1 (`VT_PROCESS` + `KD_GRAPHICS`, echo off) and listens on
`/run/greetings/greetings.sock` (root:greetings, device grant),
`/run/greetings/greetd.sock` (the IPC socket) and `/run/greetings/control.sock`
(root:greetings, the brightness and audio quick-control service). Nothing
changes until the daemon restarts; the greeter owns the seat, so it cannot
start under a running GNOME session — restart `greetingsd` from a text console
or after logging out.

## Prove it

1. The test host boots to Greetings on tty1: the clock, the accounts by
   display name, and the top-right status glyphs (network when connected,
   brightness, audio, battery on a laptop, and Power).
2. A correct password starts the selected desktop session on the same tty1,
   with no console flash: the greeter's last frame stays until mutter draws.
   With two sessions installed, the Session selector appears and Left/Right
   switches it.
3. A wrong password shows the banner, clears the field and keeps the greeter.
4. `systemctl status greetingsd` is `active (running)`; `journalctl -u
   greetingsd` shows no restart loop and answers the watchdog (`WatchdogSec=10`).
5. `sudo pkill -9 -f /usr/lib/greetings/greetings` and the daemon starts the
   greeter again within a second.
6. The console never shows: `sudo greetings --vt-mode /dev/tty1` prints
   `graphics` at the login screen, after a login, after a logout and after a
   re-login. At F2: `sudo greetings --vt-mode /dev/tty2` prints `text`, and
   Ctrl+Alt+F2 still opens a console.
7. The sockets are there: `ls -l /run/greetings/greetings.sock
   /run/greetings/control.sock` are `root:greetings` (0660), and
   `/run/greetings/greetd.sock` answers an IPC exchange.
8. The polkit rule lets only the `greetings` user power off:
   `journalctl -u polkit` shows no denial for `org.freedesktop.login1.power-off`.

## Service hardening and the session

`greetingsd.service` enables `ProtectKernelModules=yes`, `ProtectKernelLogs=yes`
and `ProtectClock=yes`, and drops `CAP_SYS_RAWIO`, `CAP_SYS_BOOT`,
`CAP_SYS_MODULE`, `CAP_MAC_ADMIN`, `CAP_MAC_OVERRIDE`, `CAP_SYS_PACCT` and
`CAP_LINUX_IMMUTABLE` from `CapabilityBoundingSet`. Its cgroup-scoped filters
are `DevicePolicy=closed` with `DeviceAllow` for `char-drm`, `char-input`, `char-alsa`,
`/dev/tty1`, `/dev/tty` and `/dev/console`, and `IPAddressDeny=any`; the
session leaves the unit cgroup through `pam_systemd` into `session-N.scope`.
It deliberately does not set `NoNewPrivileges`, `ProtectHome`,
`ProtectSystem=strict`, `PrivateTmp`, `PrivateDevices`, `PrivateNetwork`,
`RestrictAddressFamilies` or syscall filters: the daemon starts the desktop
session in the same process tree and they would be inherited by the user
session. The VT release/acquire signals are consumed by a dedicated
`sigtimedwait` pump thread; every spawned child gets an empty signal mask.

## Site options

### The suspend hand-over wait (owner)

GNOME's settings daemon (`gsd-power`) and GNOME Shell hold a delay inhibitor
("GNOME needs to lock the screen") while the session is unlocked; logind waits
for the last inhibitor, capped by `InhibitDelayMaxSec`. Debian's
`unattended-upgrades` drop-in raises that cap to 30 s so a dpkg run can finish
at shutdown. On GNOME 51 the wait can reach the full 30 s after a suspend
request or an unlock that races it; the same wait reproduces with GDM
(Launchpad #2172178), and Greetings is not in the inhibitor chain. Keep 30 s
unless a probe on a settled session names the holder with
`systemd-inhibit --list` and measures the lock time; read
`InhibitDelayMaxUSec` with `busctl` as below. A 5 s cap bounds the wait, but it
also cuts the upgrade window and can let a suspend proceed before the shield
is up. Set it in the infrastructure role (never in this package) and reload
logind without restarting it:

```sh
sudo systemctl kill -s HUP systemd-logind
busctl get-property org.freedesktop.login1 /org/freedesktop/login1 \
  org.freedesktop.login1.Manager InhibitDelayMaxUSec
```

### The lock guard and its limits

Greetings reads logind's `PreparingForSleep` before it calls `UnlockSession`; a
password typed while a suspend is pending is refused with "The system is
preparing for sleep." and the session stays locked across the suspend. After
`UnlockSession` returns, the daemon reads `PreparingForSleep` again: if a
suspend started in that window, it calls logind `LockSession` so the session
goes to sleep locked. If logind is unreachable or times out on the read, the
guard falls back to the normal unlock path (worst case about 10 s of latency on
a worker thread, not the main loop).

### The console at logout, restart and shutdown

The daemon keeps tty1 in graphics mode across session teardown and stops, and
clears the console buffer while a session runs; logind's VT restore during
logout does not show the text console. At poweroff/reboot Plymouth owns the
shutdown screen; `greetings-console.service` is skipped when
`/usr/sbin/plymouthd` is installed and only restores the text console on hosts
without Plymouth. A manual `systemctl stop greetingsd` leaves tty1 in graphics
mode:

```sh
sudo greetings --release-vt /dev/tty1
```

## Rollback

The package rolls back on removal: `sudo dpkg -r greetings` — its `prerm`
stops and disables `greetingsd.service` and `greetings-console.service`, and
its `postrm` restores the `display-manager.service` alias. To switch by hand
without removing the package, disable `greetingsd.service`, point
`display-manager.service` at the host's display manager and enable it.

## Troubleshooting

| Symptom | First check |
| --- | --- |
| black screen, no greeter | `journalctl -u greetingsd`; the daemon holds tty1 and the DRM card |
| greeter starts, then exits | `--self-test` locally; the socket path `/run/greetings/greetings.sock` |
| "authentication failed" with the right password | the keyboard layout first: the daemon passes `XKB_DEFAULT_*` from `/etc/default/keyboard`; then `sudo faillock --user <account>`: three failures lock the account until `--reset` |
| "authentication service is unreachable" | `journalctl -u greetingsd -b`; the IPC socket is `/run/greetings/greetd.sock` |
| no account listed | `/etc/passwd` shells: `nologin` accounts are hidden by design |
| session starts then falls back to the greeter | the session command (`/usr/bin/gnome-session`) and `journalctl -u greetingsd` |
| a text console flashes between the greeter and GNOME | `sudo greetings --vt-mode /dev/tty1`: it must print `graphics`; the daemon must hold DRM master during the handover |

## Package files and layout

The package installs one product: the `greetings` greeter, the `greetingsd`
root daemon, the PAM service, the polkit rule, the D-Bus system policy and the systemd unit. `build-deb.scs`
is the only builder: the package is assembled by hand, not by `dpkg-buildpackage`,
so `debian/rules` would be a second, drifting path and is not shipped.

## Files

| File | What it does |
| --- | --- |
| `build-deb.scs` | the only builder: publishes both Native AOT binaries, stages the package and runs `dpkg-deb --build` |
| `systemd/greetingsd.service` | the daemon unit: `Type=notify`, `WatchdogSec=10`, `TTYPath=/dev/tty1`, `Conflicts=getty@tty1.service`, `Restart=always`, `Alias=display-manager.service`, `DeviceAllow` for DRM, input, ALSA (`char-alsa`) and tty |
| `systemd/greetings-console.service` | text-console fallback at poweroff/reboot when Plymouth is absent; skipped when `/usr/sbin/plymouthd` exists |
| `pam.d/greetings` | the PAM service, modelled on Debian's GNOME display-manager PAM service: `pam_nologin`, the `common-*` stacks, `pam_loginuid`, locale environment, gnome-keyring |
| `polkit/50-greetings.rules` | the two logind power actions for the `greetings` user only, nothing else |
| `dbus/org.gnome.DisplayManager.conf` | the narrow system-bus policy: root may own `org.gnome.DisplayManager`; the session may only read the Manager properties, register its session or display, open the reauthentication channel and call `LocalDisplayFactory.CreateTransientDisplay`; the package diverts `gdm3`'s broader `/usr/share/dbus-1/system.d/gdm.conf` while installed and restores it on removal |
| `debian/control` | source and package metadata, dependencies and description |
| `debian/greetings.postinst` | creates the `greetings` user and `/var/lib/greetings`, disables competing display-manager units when present, enables `greetingsd.service` and `greetings-console.service`, points `display-manager.service` at the daemon |
| `debian/greetings.prerm` | on removal, stops `greetingsd.service` and disables `greetingsd.service` and `greetings-console.service` |
| `debian/greetings.postrm` | on removal, restores the `display-manager.service` alias; on purge, removes `/var/lib/greetings` and the `greetings` user and group |
| `debian/greetings.1` | the man page of the `greetings` binary |
| `debian/changelog`, `debian/copyright`, `debian/greetings.lintian-overrides` | the Debian changelog, the copyright file and the lintian overrides |
| `presets/workstation.json`, `presets/server.json` | ready-made branding presets shipped under `/usr/share/benmoussa/greetings/presets/` |
| `DEPENDENCIES`, `greetings-dependencies.spdx` | the dependency list and the SBOM |

## Layout

| Path | What |
| --- | --- |
| `/usr/lib/greetings/greetings` | the Native AOT greeter binary |
| `/usr/lib/greetings/greetingsd` | the Native AOT root daemon |
| `/usr/bin/greetings` | a link to the greeter binary |
| `/usr/share/benmoussa/greetings/` | the default background, logo and presets |
| `/etc/benmoussa/greetings/config.json` | the optional branding file (conffile) |
| `/etc/pam.d/greetings` | the PAM service |
| `/usr/lib/systemd/system/greetingsd.service` | the daemon unit owning tty1 |
| `/usr/lib/systemd/system/greetings-console.service` | restores the text console at shutdown when Plymouth is absent |
| `/usr/share/polkit-1/rules.d/50-greetings.rules` | logind power actions for the `greetings` user only |
| `/usr/share/dbus-1/system.d/org.gnome.DisplayManager.conf` | D-Bus system policy for the root daemon's `org.gnome.DisplayManager` name, the lock-screen calls and `LocalDisplayFactory.CreateTransientDisplay` |
| `/var/lib/greetings/last-session/` | the session last used, per account |
| `/usr/share/man/man1/greetings.1.gz` | the man page |
| `/usr/share/doc/greetings/` | the notices, the licences, the changelog |

The `greetings` system user runs the greeter; the root daemon starts it with
`--devices /run/greetings/greetings.sock` and grants it the DRM card, the input
devices and the terminal. The user owns `/var/lib/greetings` and nothing else.

## Removing

```sh
sudo dpkg -r greetings
```

The package's `prerm` stops and disables `greetingsd.service` and
`greetings-console.service`, and its `postrm` restores the
`display-manager.service` alias. To switch by hand, without removing the
package, disable `greetingsd.service` and point `display-manager.service` at
the previous display manager.
