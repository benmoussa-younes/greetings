# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.0] - 2026-12-25

### Added

- The login screen shows an avatar rail when more than one account exists,
  keeps the selected identity in the card and presents desktop sessions as a
  chip with a vertical popover grouped by session kind; aliased session files
  with the same command and desktop name collapse to the shorter name.
- The top-right status stack replaces the load, memory and uptime text with
  network, brightness, audio, battery and power glyphs; battery, network and
  quick-control glyphs show their current value on hover.
- The network glyph follows NetworkManager connection events and shows the
  connected SSID for Wi-Fi or the interface name for Ethernet on hover.
- Brightness and audio popovers adjust from a click, a drag or the arrow keys;
  the daemon serves them through a restricted control socket backed by the
  sysfs backlight and the ALSA master playback volume, and brightness is
  clamped to 5-100 % so the display cannot go black.
- Power popover rows show a glyph with text and perform Restart or Shut down
  immediately with no confirmation popover. The popover opens without a
  preselected action, arrow keys move between rows and Enter activates only a
  focused row.
- GNOME Shell's Switch User and lock-screen Other User actions log the running
  session out through the GNOME session manager and return to the Greetings
  login screen, matching the Log Out flow; session-preserving fast user
  switching still needs a second virtual terminal.
- Suspending the system from a GNOME session also logs the session out through
  the GNOME session manager, so resuming lands on the Greetings login screen.

### Changed

- The status stack is now the only pre-login status surface; the old
  load/memory/uptime line and bottom-right power buttons are removed.
- The daemon checks the console guard less often while idle, reducing idle CPU
  use while keeping the text-mode recovery path immediate.
- Brightness and audio changes are serialized and coalesced so rapid slider
  drags do not flood the control service.

### Fixed

- Duplicate GNOME Wayland entries in the session picker collapse to one
  canonical entry, and labels no longer repeat the session kind.
- Unknown user or session selections fall back to the first available entry,
  and virtual network interfaces without a physical device are ignored.
- GNOME lock-screen "Other User" and Switch User no longer leave the lock
  screen stuck on the current account: the daemon requests a GNOME session
  logout and the Greetings login screen returns.
- Switch User logout requests are accepted only from the active session user.

## [0.2.1] - 2026-12-24

### Added

- The session environment carries the selected session's desktop name for
  both Wayland and X11 sessions.

### Fixed

- The daemon no longer forces the greeter terminal back for the first 20
  seconds after it starts, so switching to another tty takes effect and the
  greeter returns when tty1 is selected again.
- The greeter no longer writes hover and click debug lines to stderr or
  enables duplicate Avalonia trace logging in its own builder.
- The package installs a narrow D-Bus system policy that lets the root daemon
  own `org.gnome.DisplayManager` and lets the session read the version property,
  register its session or display and open the reauthentication channel, so the
  lock screen authenticates instead of logging `the display-manager service is
  unavailable`; if `gdm3` is installed its broader `gdm.conf` policy is
  diverted for the installation and restored on removal.
- X11 sessions get `GDK_BACKEND=x11` instead of a stale `wayland` value, while
  Wayland sessions keep `GDK_BACKEND=wayland`.
- After `plymouth quit --retain-splash` the daemon waits a bounded time for
  plymouthd to exit and retries DRM master acquisition before the first greeter
  grant, instead of failing once on a master still held by Plymouth; the normal
  first-attempt path is unchanged.
- The daemon starts the desktop session the greeter selected and passes its
  environment, instead of always starting the fixed default session.
- On shutdown or reboot the greeter stays paused under the graphics console
  and the terminal is reclaimed before waiting for the logind record.
- Returning from a session starts a fresh greeter instead of resuming the
  paused one, so the sign-in screen is drawn reliably after Log out or Switch
  user; stopping a paused greeter no longer waits for the kill timeout.
- The daemon grants the active session user read access to the input devices
  for the duration of the session and revokes it when the session ends, so a
  normal account without the input group can use the mouse and keyboard in
  the Foyer session.
- The handover after a session shows a plain green background, prepares the
  next green curtain on the new card before the old master is dropped, and
  switches the master and curtain back within the same grant, so the text
  console stays hidden; the new greeter opens a fresh DRM file (no stale
  page-flip events or leftover GPU buffers across sessions). Each grant
  releases the previous card; input access is kept across restarts and the old
  paused greeter is discarded without waiting.
- The greeter uses the embedded Inter font on the DRM path and reaches the
  first frame faster after the handover.

## [0.2.0] - 2026-12-21

### Added

- The greeter shows a Session selector when more than one desktop session is
  installed: Left/Right cycles the selection, the choice is remembered per
  account and the session list reloads when a session ends. Single-session
  hosts keep the screen unchanged.

### Fixed

- The greeter reloads the account list after a session ends, so an account
  deleted or changed during the session is refreshed before the next sign-in.
- Clicking an account in the greeter list with the pointer selects it instead
  of only the arrow keys changing the selection.
- Restart and Shut down confirmations name the action, default to Cancel and
  treat Enter as cancel instead of confirming.

## [0.1.5] - 2026-12-20

### Changed

- User paths and packaged presets use the `benmoussa` vendor:
  `/etc/benmoussa/greetings/` and `/usr/share/benmoussa/greetings/`.
- The legacy mark document is retired; the owner copyright remains.

### Fixed

- The Debian package installs `/etc/benmoussa/greetings/config.json` as a
  conffile and the assets and presets under
  `/usr/share/benmoussa/greetings/`; the binaries read
  `/etc/benmoussa/greetings/config.json` and the default configuration points
  `backgroundPath`, `logoPath` and `badgePath` under
  `/usr/share/benmoussa/greetings/`.
- Upgrading from 0.1.4 copies an existing greeting branding configuration to
  the new `/etc/benmoussa/greetings/config.json` and rewrites the shared asset
  paths to `/usr/share/benmoussa/greetings/`.

## [0.1.4] - 2026-12-18

### Changed

- Core is pinned to v0.5.0, which brings the shared Verdant Signal theme and
  dismissible notifications.
- The Debian package is built by `packaging/build-deb.scs` instead of
  `packaging/build-deb.sh`.
- User XDG paths use the `benmoussa` vendor.
- The README follows the house sections, the configuration reference moved to
  `packaging/INSTALL.md`, and the repository no longer ships the legacy agent
  instructions.

### Fixed

- The lintian override records why `greetings-console.service` is wanted by
  `shutdown.target`, so the package builds without warnings.

## [0.1.3] - 2026-12-17

### Fixed

- The daemon keeps tty1 in graphics mode and clears the console buffer across
  the Plymouth-to-greeter boot handoff, session teardown and greeter display, so
  neither the boot handoff nor logind's VT restore flashes the text console;
  adopted sessions are noticed on the monitor cadence instead of once a second.
- The shutdown console fallback unit is skipped when Plymouth is installed, so
  the shutdown and reboot splash keeps the screen instead of systemd's wall
  broadcast console.

## [0.1.2] - 2026-12-17

### Fixed

- The daemon ignores logind's `.ref` session reference FIFOs when it looks for a
  session on the greeter terminal, so a host whose logind keeps session
  references no longer blocks before the sockets are opened.
- The session worker stays alive as the logind session leader and launches the
  session command as its child, so the PAM session reference survives the exec
  and the GNOME session no longer ends immediately after login on logind builds
  that track sessions with a reference FIFO.

## [0.1.1] - 2026-12-16

### Fixed

- The package only disables `gdm.service` and `greetd.service` when their unit
  files are installed, so `dpkg -i` no longer prints a false "Unit greetd.service
  does not exist" error on hosts without `greetd`.

## [0.1.0] - 2026-12-14

### Added

- GitHub Actions CI and release workflows: licence check, workflow lint,
  reusable gate on a clean runner, Debian package build and self-test,
  signed-tag guard, source archive verification, SBOM, checksums, build
  provenance attestation and release notes.
- A real 1280x720 capture of the Greetings login screen in
  `media/greeter-login.png`.
- `greetingsd`, a root login daemon that owns tty1 (`VT_PROCESS` + `KD_GRAPHICS`,
  echo off), grants the unprivileged greeter the DRM card, the input devices and
  the terminal over the root:greetings socket `/run/greetings/greetings.sock`,
  and speaks the greetd-compatible IPC on `/run/greetings/greetd.sock`.
- PAM authentication in a per-attempt worker process, with the service
  `packaging/pam.d/greetings` modelled on Debian's GNOME display-manager PAM service (`nologin`,
  the `common-*` stacks, `loginuid`, locale environment, gnome-keyring).
- The same-VT handover: the GNOME session starts on the same tty1, the daemon
  keeps the granted DRM file open, drops master, and the greeter's last frame
  stays on screen until mutter draws — no console flash.
- The GDM-compatible lock verifier: `greetingsd` serves
  `org.gnome.DisplayManager` and hosts the private `UserVerifier` server, so
  GNOME Shell's lock screen checks the unlock password through the same PAM
  worker (the `greetings` PAM service), then unlocks the session through
  logind.
- `greetingsd.service`: `Type=notify`, `WatchdogSec=10`, `TTYPath=/dev/tty1`,
  `Conflicts=getty@tty1.service`, `Restart=always`,
  `Alias=display-manager.service`; `greetings-console.service` returns tty1 to
  the text console at shutdown and reboot.
- Keyboard navigation with `Up`/`Down`/`Escape`, dead keys through the xkb
  compose table, a Caps Lock indicator, and the XKB model, layout, variant and
  options read from `/etc/default/keyboard`.
- Display names (the GECOS field) in the account list.
- The evdev keyboard backend and the absolute-touchpad pointer backend, drawing
  directly on DRM/KMS (`greetings --devices`, `greetings --drm`).

### Changed

- The greeter is drawn directly on DRM/KMS instead of in a nested Wayland
  compositor session.
- The default branding assets are licensed under GPL-2.0-or-later; the
  combined product remains GPL-3.0-or-later.
- The greeter uses the shared brand system: the dark brand tokens
  (`#0E1815` paper, `#14231F` surface, `#10B981` accent, `#020D09` text on
  accent), a cardless centred authentication column, the clock and title in the
  top-left, status and battery in the top-right, and the power actions in the
  bottom-right. The embedded logo is the flat Greetings mark and the default
  background is the dark Tide wave.
- The greeter shows the edition footer at the bottom left, with
  `Workstation Edition` in large bold type, and the Workstation badge at the
  bottom centre; both are configurable (`footer`, `badgePath`).
- The sign-in column is a translucent brand card with an account avatar, a
  labelled password field with a Show/Hide reveal control, a focus accent,
  an inline alert banner and an arrowed Sign in button.
- Deployment uses `apt-get install --reinstall`, never during a live session.
- Rollback: remove the package (`dpkg -r greetings`), or disable
  `greetingsd.service` and point `display-manager.service` at the previous
  display manager.

### Fixed

- The password placeholder keeps the brand text colour instead of the dark
  default placeholder.
- The daemon claims tty1 in graphics mode and quits Plymouth itself after the
  claim, before spawning the greeter; the D-Bus verifier starts after the
  greeter, so no text console appears between Plymouth and Greetings.
- The daemon re-claims tty1 and disables echo after Plymouth quits and at
  every session end, so logging out returns straight to the greeter and the
  typed password never reaches the console.
- The prerm stops and disables the daemon before the unit files are removed,
  so a package removal leaves no dangling enable symlinks or running daemon;
  purge also removes `/run/greetings`.
- The greeter stays idle: the clock ticks on the minute boundary, the status
  and battery line refreshes every 30 s, the focused password field keeps a
  steady caret, and the Avalonia render timer runs on the UI thread; the VT
  signal pump blocks on `signalfd`/`eventfd` instead of a 25 ms poll and the
  verifier worker waits without a 200 ms timeout.
- A malformed greetd request frame (a non-object JSON root or a non-string
  type) now returns an error instead of terminating the daemon.
- Session startup checks every privilege-drop step and refuses to exec when
  `setsid`, `setgid`, `setgroups` or `setuid` fails.
- The lock verifier checks that the terminal session belongs to the verified
  account before unlocking, and a failed session creation clears the previous
  session state.
- The greeter starts through a self-exec `posix_spawn` helper instead of a
  fork in the multithreaded daemon; spawned children reset the VT signal mask.
- The same-VT handover waits for the paused greeter to actually stop instead
  of sleeping a fixed 400 ms before dropping DRM master and starting the GNOME
  session.
- A successful login fades the greeter UI to the brand background and hides
  the greeter pointer before the handover; the greeter restores both when the
  session ends and returns.
- The PAM session is opened while the greeter fades, before the DRM handover,
  so the user manager starts in parallel with the transition.
- VT release and acquire signals are consumed by a dedicated `sigtimedwait`
  pump thread; `VT_SETMODE` and reclaim run on that long-lived thread.
- The daemon checks `SO_PEERCRED` on both Unix sockets and only grants the DRM
  card and terminal to the current greeter before a session starts.
- `greetingsd.service` enables `ProtectKernelModules`, `ProtectKernelLogs` and
  `ProtectClock`, drops unused capabilities from `CapabilityBoundingSet`, and
  restricts devices (`DevicePolicy=closed` with DRM/input/tty/console allows)
  and IP sockets (`IPAddressDeny=any`) in its cgroup.
- The greeter keeps the Restart and Shut down hover state on the DRM pointer,
  shows a more visible password field, and shows an indeterminate spinner while
  signing in without darkening the primary button or the field.
- The evdev readers timestamp events with `CLOCK_MONOTONIC`
  (`EVIOCSCLOCKID`), the same clock as the resume gate, so the session's queued
  keys and pointer events are dropped instead of replayed into the greeter.
- The lock verifier completes through logind `UnlockSession`; the switchable
  GDM auth service is declined so the password flow owns the lock.
- A correct password typed while logind is preparing for sleep keeps the
  session locked instead of unlocking before the suspend; if the suspend
  starts between that check and the unlock, the daemon records the state again
  and re-locks the session. The lock screen stays up and the session resumes
  locked.
- The greeter resumes after a logout/session end only after the VT is reclaimed
  in graphics mode and the first frame is acknowledged; a resume clears the
  stale field before the input gate opens and drops the first 250 ms of input.
- The worker exit status is captured once, so the session ends with status 0
  instead of `-1`.
- The daemon starts the greeter after both sockets are bound and backs off
  after an early exit.

### Removed

- greetd and cage from the design; the daemon now speaks the greetd-compatible
  IPC itself.
- `greetings-vt.service` and `greetings-vt-claim.service`; tty7 and the
  console-mode re-assertion are gone, the daemon owns tty1 directly.
- The session selector and the X11 session listing; the GNOME session on tty1 is
  fixed.

### Security

- The package ships every third-party licence text, an accurate Debian
  copyright file and an SBOM that covers the linked NuGet and Core components.
- The diagnostic command no longer reports the password length or composition.
- The typed password travels only over the root-owned socket to PAM, is masked
  in the UI, and is never logged, written to disk or echoed.
- The lock verifier checks the peer uid and only unlocks the running session
  user's session after PAM succeeds.
- The polkit rule grants the `greetings` user only the two logind power actions
  and nothing else.

[Unreleased]: https://github.com/benmoussa-younes/greetings/compare/v0.3.0...HEAD
[0.3.0]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.3.0
[0.2.1]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.2.1
[0.2.0]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.2.0
[0.1.5]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.1.5
[0.1.4]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.1.4
[0.1.3]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.1.3
[0.1.2]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.1.2
[0.1.1]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.1.1
[0.1.0]: https://github.com/benmoussa-younes/greetings/releases/tag/v0.1.0
