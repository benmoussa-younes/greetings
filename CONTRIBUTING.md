# Contributing

External contributions are not accepted: the project is published so the
operator can build and audit it. A fork is the supported way to change it.

If you build from a fork:

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tools/scripts/binaries/core-dependency.scs
dotnet build Greetings.slnx -c Release
scripts run  tools/scripts/binaries/gate.scs
```

One concern per commit, English and imperative subject, a body that says why.
The gate must print `VERDICT: PASS` and the owner reviews the change. Never
remove GDM, never run the greeter as root, never log a password.
