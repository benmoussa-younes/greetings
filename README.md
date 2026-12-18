# Greetings

Greetings is a graphical login manager for Debian: a full-screen Avalonia
greeter drawn directly on DRM/KMS, and the root daemon `greetingsd` that owns
tty1, authenticates through PAM and starts the GNOME session on the same tty1.

![Greetings login screen](media/greeter-login.png)

## Why

For a Debian GNOME workstation that wants a small, auditable login stack
instead of a full display-manager suite. The unprivileged greeter never
elevates and speaks only a local JSON IPC protocol to `greetingsd`, which owns
the virtual terminal, PAM in a per-attempt worker and the session.
Authentication hands the GNOME session over on the same tty1 without a console
flash.

The binaries require an x86-64-v3 processor (Haswell, 2013 or later).

## Get started

On the build host (Debian with the .NET 10 SDK and the Scripts interpreter):

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tools/scripts/binaries/core-dependency.scs
./packaging/build-deb.scs
scp artifacts/greetings_*.deb <user>@<test-host>:
```

On the test host, never during a live session:

```sh
sudo apt-get install --reinstall ./greetings_*.deb
sudo systemctl restart greetingsd
sudo greetings --vt-mode /dev/tty1
```

The last command prints `graphics` when the greeter owns tty1. The install,
configuration, acceptance, hardening and rollback procedures are in
[`packaging/INSTALL.md`](packaging/INSTALL.md).

## Help

- Security: report privately as described in [`SECURITY.md`](SECURITY.md).
- Changes: [`CHANGELOG.md`](CHANGELOG.md).
- Licence: the program is GPL-3.0-or-later and the documentation is
  CC-BY-SA-4.0, see [`LICENSE`](LICENSE) and [`LICENSES/`](LICENSES/); the
  third-party components are in [`THIRD-PARTY`](THIRD-PARTY) and
  [`NOTICE`](NOTICE), and the copyright and names are in
  [`TRADEMARK.md`](TRADEMARK.md).

## Contributing

- External contributions are not accepted: fork the project to change it.
- Workflow: [`CONTRIBUTING.md`](CONTRIBUTING.md).
- Security reports: [`SECURITY.md`](SECURITY.md), never a public issue.

## Maintainers

- Maintained by Younes BENMOUSSA.
- Status: published so the operator can build and audit it; issues are closed.
- No email address is published in this README.
