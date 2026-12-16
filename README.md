# Greetings

Greetings is a graphical login manager for Debian that replaces GDM: the root
daemon `greetingsd` owns tty1, authenticates through PAM and starts the GNOME
session on the same tty1, while the full-screen Avalonia greeter draws directly
on DRM/KMS.

![Greetings login screen](media/greeter-login.png)

## Why

For a Debian GNOME workstation that wants a small, auditable login stack
instead of a full display-manager suite. The unprivileged greeter never
elevates and speaks only a local JSON IPC protocol to `greetingsd`, which owns
the virtual terminal, PAM in a per-attempt worker and the session. Authentication
hands the GNOME session over on the same tty1 without a console flash. GDM stays
installed but disabled, one `systemctl` away, and the package never removes it.

The binaries require an x86-64-v3 processor (Haswell, 2013 or later).

## Get started

On the build host (Debian with the .NET 10 SDK and the Scripts interpreter):

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tools/scripts/binaries/core-dependency.scs
./packaging/build-deb.sh
scp artifacts/greetings_*.deb <user>@<test-host>:
```

On the test host, never during a live session:

```sh
sudo apt-get install --reinstall ./greetings_*.deb
sudo systemctl restart greetingsd
sudo greetings --vt-mode /dev/tty1
```

The last command prints `graphics` when the greeter owns tty1. The detailed
procedure, the acceptance checks, the hardening notes and the rollback to GDM
are in [`packaging/INSTALL.md`](packaging/INSTALL.md).

## Help

- Issues: <https://github.com/benmoussa-younes/greetings/issues>
- Security: report privately as described in [`SECURITY.md`](SECURITY.md)
- Contributing: external contributions are not accepted. Fork the project to
  change it; see [`CONTRIBUTING.md`](CONTRIBUTING.md)
- Changes: [`CHANGELOG.md`](CHANGELOG.md)
- Licence: the program is GPL-3.0-or-later and the documentation is
  CC-BY-SA-4.0, see [`LICENSE`](LICENSE) and [`LICENSES/`](LICENSES/); the
  third-party components are in [`THIRD-PARTY`](THIRD-PARTY) and
  [`NOTICE`](NOTICE), and the names and marks are in
  [`TRADEMARK.md`](TRADEMARK.md)

## Maintainers

Maintained by Younes BENMOUSSA.
