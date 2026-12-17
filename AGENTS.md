# AGENTS.md — Greetings

A graphical login manager for a Debian host. The root daemon
`greetingsd` owns tty1 (`VT_PROCESS` + `KD_GRAPHICS`, echo off), hands the
unprivileged greeter the DRM card, the input devices and the terminal over a
root:greetings socket, authenticates through PAM in a per-attempt worker
process, and starts the GNOME session on the same tty1 (same-VT handover: the
daemon keeps the granted DRM file open, drops master, and the greeter's last
frame stays until mutter draws). Greetings is the Avalonia window the operator
sees. The repository ships one product, not a library and not a tool.

## Gates

Gate profile: csharp-app + greeter

The gate is `tools/scripts/binaries/gate.scs` and the only entry point. It runs
the mandatory checks `tree`, `secrets`, `build`, `format`, `analyzers`, `tests`,
`integration`, `aot`, `packaging`, `sbom`, `core`, `reuse`, `shellcheck`,
`greeter` and `self`, writes `$TMPDIR/opencode/greetings/logs/gate.log` and
prints one `VERDICT` line.

## Build and test

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1   # Debian ships no ICU

dotnet build Greetings.slnx -c Release
dotnet test  Greetings.slnx -c Release --no-build
scripts check --deny-warnings tools/scripts/binaries/gate.scs
scripts run tools/scripts/binaries/gate.scs        # one VERDICT line, exit 0/1
```

The gate needs Git, `reuse`, `shellcheck`, the Native AOT toolchain and the
Scripts interpreter on `PATH`; it writes nothing tracked and keeps its publish
and log trees under `$TMPDIR/opencode/greetings`. A tree without `.git` is
supported: the tree and search routes walk the file system instead of the index.

## Core

Core is source-only and pinned by [`CORE_VERSION`](CORE_VERSION) (`v0.4.2`) and
[`CORE_COMMIT`](CORE_COMMIT)
(`5457859597abe7c4ab15a6699bf833968236a7ff`). It is never a NuGet package, never
vendored and never the developer's sibling checkout. A gitignored clone at
`build-dependencies/core` is the only source:

```sh
tools/scripts/binaries/core-dependency.scs           # clone at the pin and verify
tools/scripts/binaries/core-dependency.scs --refresh # re-clone
```

The projects reference `../../build-dependencies/core/src/...`; the pin and the
references change in the same commit as the API adaptation. The bootstrap
rejects a linked worktree, any other origin, a tag that is not the pin, a commit
that is not `CORE_COMMIT` and a dirty tree; the remediation is
`rm -rf build-dependencies/core` and a rerun.

## Conventions

- No comment: a code file carries only its two SPDX header lines; a `.scs` file
  keeps its shebang. A reason lives in the commit body, the test name or a card.
- Three assemblies: `Greetings.Core` is headless and holds the IPC client, the
  models, the Linux adapters and the branding; `Greetings.App` is the Avalonia
  window, its presenter and its view, with the evdev keyboard and the
  absolute-touchpad pointer backends; `Greetings.Daemon` is the root daemon:
  PAM, the VT, the device grants and the session.
- MVP: the passive view publishes an immutable `GreeterSnapshot`; commands and
  the typed password travel back as ids and a typed value. No business rule in
  code-behind, no DI container, no service locator.
- `Result<T>`/`CoreError` for an expected failure; an exception is a bug.
- Native AOT only: `PublishAot` on the executable, `IsAotCompatible` and the
  trim analyzer on the library. No reflection, no dynamic code, no runtime
  codegen. The app targets `x86-64-v3` (AVX2, BMI2, FMA; Haswell 2013+).
- Every package version is central in `Directory.Packages.props`. Only nuget.org.
- The product names Core, Avalonia and the Inter font in `NOTICE` and
  `THIRD-PARTY`.

## Security

- No secret in a tracked file, a command line, a log or a process argument. The
  password is typed in a masked field, sent to PAM over the root-owned socket
  and never logged, never serialised to disk, never echoed.
- The greeter runs as the unprivileged `greetings` user and never elevates: no
  `sudo`, no `pkexec`, no process spawn, no shell. `Restart` and `Shut down` go
  through logind on the system bus; `packaging/polkit/50-greetings.rules` gives
  that one user the two power actions and nothing else.
- `greetingsd` authenticates: PAM runs in a per-attempt worker process of the
  daemon, and the session belongs to the daemon. The greeter speaks the IPC
  protocol and nothing else.
- The last session of an account is the only state on disk, owner-only under
  `/var/lib/greetings/last-session/`, written atomically.
- The package disables `gdm.service` and never removes a package it does not
  own.
- A vulnerability report is private: follow `SECURITY.md`.

## Repository facts

- The session is fixed: the daemon starts the GNOME session on tty1; the login
  screen has no session selector.
- `greetingsd.service` is `Type=notify` with `WatchdogSec=10`,
  `TTYPath=/dev/tty1`, `Conflicts=getty@tty1.service` and `Restart=always`; the
  daemon claims tty1 as `VT_PROCESS` in `KD_GRAPHICS` with echo off. The
  same-VT handover starts GNOME on the same tty1: the daemon keeps the granted
  DRM file open, drops master, and the greeter's last frame stays on screen
  until mutter draws. `greetings --vt-mode /dev/tty1` prints the mode the
  kernel holds and changes nothing.
- The daemon listens on `/run/greetings/greetings.sock` (root:greetings; it
  grants the DRM card and the terminal as descriptors and the input devices as
  paths, ACLs applied) and on the IPC socket beside it,
  `/run/greetings/greetd.sock`.
- The product is `Greetings`. The code prefix is `Greetings.` for the
  assemblies, the namespaces and the test projects; the binaries and the system
  user stay `greetings` and `greetingsd`.
- Product version `0.1.3`; licence `GPL-3.0-or-later`; documentation
  `CC-BY-SA-4.0`.
- Core pin `v0.4.2`; the binaries are `greetings` and `greetingsd`; the system
  user is `greetings`; the Wayland app id is `greetings`.
- The packaged config under `/etc/bitcrafts/greetings/` and assets under `/usr/share/bitcrafts/greetings/` are the documented system-path exception; user XDG paths use vendor `benmoussa`.
- Configuration is `/etc/bitcrafts/greetings/config.json`, with embedded
  defaults when it is absent or broken. Assets are
  `/usr/share/bitcrafts/greetings/`.
- The PAM service is `/etc/pam.d/greetings`, modelled on Debian's
  `gdm-password`.
- The build host builds and a separate Debian test host proves the package.
  `packaging/INSTALL.md` holds the copy, the install, the acceptance checks and
  the rollback; the build host is never modified.
- A release is a signed tag `v<version>` and the `.deb` of that version.

## Commits and releases

- One branch per task, `work/<slug>`; one concern per commit; English, imperative subject; the body says why.
- Delegated under the skill gates: branch push, auto-merge after a fresh review bound to the head sha with all checks green, signed-tag release and pending-deployment approval per `OWNER.md`; any missing precondition stops for the owner.
- A change lands on `main` only when the gate prints `VERDICT: PASS`; the owner
  reviews the change and orders the release.

## Limits

- DRM/KMS only: the greeter draws directly on the card; no X11 greeter, no
  compositor, no session manager, no session selector.
- `greetingsd` is the engine; PAM policy, the VT and the session belong to it.
- External contributions are not accepted; a fork is the supported way.
