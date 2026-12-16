# Security policy

## Reporting

Report a vulnerability privately to
<younes.benmoussa@bit-crafts.com>, or through the private security advisory of
the repository. Do not open a public issue. Expect an answer within seven days.

## Scope

Greetings is a login manager: the unprivileged greeter displays state and sends
the typed value over the root-owned socket to `greetingsd`, which owns tty1,
authenticates through PAM in a per-attempt worker process and starts the GNOME
session on the same tty1. The daemon also serves the GDM-compatible Manager and
the private lock verifier that GNOME Shell uses to unlock the session.
In scope:

- A password that reaches a log, a file, a command line or a child process.
- A path that lets an unprivileged account influence the session command, the
  configuration or the assets the greeter loads.
- A path that lets a local user drive the lock verifier or unlock a session
  they do not own.
- A failure of the greeter or the daemon that leaves the display manager
  unusable or leaves a resumed session unlocked.

Out of scope: a compromised PAM stack, a compromised account, and the physical
security of the machine.

## The rules the code keeps

- The greeter runs as the unprivileged `greetings` user; it never elevates and
  never spawns a process.
- The password is held in the view, sent once over the root-owned socket,
  authenticated by PAM in a per-attempt worker process, and never written,
  logged or echoed.
- The lock verifier checks the peer uid against the running session user and
  calls logind `UnlockSession` only after PAM succeeds.
- The last session of an account is owner-only state under `/var/lib/greetings`.
- The package disables `gdm.service` and never removes a package it does not own.
