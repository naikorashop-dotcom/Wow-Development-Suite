# PDS

**PDS** is a Windows development workspace for World of Warcraft modding projects. It provides project management, asset tools, validation, release checks, deployment helpers and optional AI integrations in one WPF application.

## Requirements

- Windows 10 or Windows 11 (64-bit)
- .NET 9 SDK for building from source
- Visual Studio 2022 with the **.NET desktop development** workload, or the `dotnet` CLI

## Build

```powershell
dotnet restore .\PDS.sln
dotnet build .\PDS.sln -c Release
```

## Publish a Windows build

```powershell
dotnet publish .\src\PDS\PDS.csproj -c Release -r win-x64 --self-contained true -o .\publish\PDS
```

The finished application will be created in `publish\PDS`.

## Privacy and secrets

This repository contains no personal configuration, saved profiles, API keys, passwords, logs or absolute user paths. API keys entered in the application are stored locally for the current Windows user and must never be committed to GitHub.

Before publishing a release, verify that the repository does not contain:

- `config.json` or local settings files
- `*-key.bin`, `.env`, certificates or private keys
- logs, backups, recovery snapshots or user profiles
- personal project folders or absolute paths

## Repository structure

```text
PDS.sln
src/
  PDS/
    Assets/
    Models/
    Services/
    Themes/
```

## Version

Current source version: **6.7.9**

## License

No open-source license has been granted yet. All rights are reserved unless a license is added by the repository owner.

## Update

- Setup wizard now opens reliably when initial setup is incomplete.
- Existing configurations from the faulty setup flow are migrated once.
- Cancelling required setup closes PDS without marking setup as complete; the wizard appears again on the next start.
- The wizard uses the Windows display language on a true first start and keeps the saved language during migration.

## Setup language
On the first start, PDS detects the Windows display language. German, English, French and Russian are supported. Unsupported system languages fall back to English. The selection can be changed in the setup wizard and is saved globally.
