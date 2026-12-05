# Contributing to HeadsetPilot

Thanks for your interest in improving HeadsetPilot! This is a small Windows app with no
third-party packages — contributions that keep it simple are very welcome.

## Getting started

You need Windows 10/11 and the .NET 10 SDK.

```
dotnet run --project tests/CoreTests/CoreTests.csproj
dotnet build HeadsetPilot.csproj -c Release
```

The tests run against a simulated headset: they do not need Bluetooth, and they do not cover
the connection code or the interface. Say in your PR which real device you tried.

## Coding conventions

- C# and WinForms, **no third-party packages**.
- Logic that can be tested goes in `Core/` or `Bmap/`, without Windows dependencies.
- Every visible string goes through `Loc.T("français", "English")`.
- Reading comes first: only show the settings a device answers to.
- Code comments are currently in French.

## Submitting changes

1. Create a feature branch from `main`.
2. Keep the change focused and describe the *why* in the PR.
3. Bump the version in `HeadsetPilot.csproj` and add a `CHANGELOG.md` entry for user-facing changes.

## Reporting bugs

Open a [GitHub issue](https://github.com/jmicaux/headsetpilot/issues) with steps to
reproduce, your Windows version, the device model and the copied log. For security issues,
see [SECURITY.md](SECURITY.md) instead.

## License

By contributing, you agree that your contributions are licensed under the
[PolyForm Noncommercial License 1.0.0](LICENSE.md) — noncommercial use only.
