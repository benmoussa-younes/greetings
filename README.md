# Greetings

A graphical login manager for Debian: a full-screen Avalonia greeter drawn
directly on DRM/KMS, and the root daemon `greetingsd` that owns tty1,
authenticates through PAM and starts the selected desktop session on the same
tty1.

![Greetings login screen](media/greeter-login.png)

## Why

- A small, auditable login stack for a Debian GNOME workstation instead of a
  full display-manager suite.
- The unprivileged greeter never elevates and speaks only a local JSON IPC
  protocol to `greetingsd`.
- `greetingsd` owns the virtual terminal, PAM in a per-attempt worker and the
  session.
- Authentication hands the selected desktop session over on the same tty1
  without a console flash; a Session selector appears when more than one
  desktop session is installed.
- The binaries require an x86-64-v3 processor (Haswell, 2013 or later).

## Get started

On a build host (Debian with the .NET 10 SDK and the Scripts interpreter):

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tools/scripts/binaries/core-dependency.scs
./packaging/build-deb.scs
```

Copy the resulting `.deb` to a Debian test host and, never during a live
session:

```sh
sudo apt-get install --reinstall ./greetings_*.deb
sudo systemctl restart greetingsd
sudo greetings --vt-mode /dev/tty1
```

The last command prints `graphics` when the greeter owns tty1. The install,
configuration, acceptance, hardening and rollback procedures are in
[`packaging/INSTALL.md`](packaging/INSTALL.md).

## Help

- Security policy and private reports: [`SECURITY.md`](SECURITY.md)
- Changes: [`CHANGELOG.md`](CHANGELOG.md)
- Licence: program GPL-3.0-or-later, documentation CC-BY-SA-4.0; see
  [`LICENSE`](LICENSE), [`LICENSES/`](LICENSES/), [`THIRD-PARTY`](THIRD-PARTY)
  and [`NOTICE`](NOTICE)
- Website: <https://bit-crafts.com>

## Contributing

- External contributions are not accepted: fork the project to change it.
- Workflow: [`CONTRIBUTING.md`](CONTRIBUTING.md)
- Security reports: [`SECURITY.md`](SECURITY.md), never a public issue.

## Maintainers

- Younes BENMOUSSA; published so the operator can build and audit it, issues
  are closed.
