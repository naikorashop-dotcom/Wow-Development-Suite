# PDS Clean Release Checklist

This repository package was prepared as a clean GitHub version.

## Removed

- Personal absolute Windows paths
- Usernames and personal developer branding
- Local configuration, profiles, logs, backups and recovery data
- Stored key files and generated secret files
- Old packaging, reset and diagnostic helper scripts
- Build output and temporary IDE files

## Renamed

- Product name: `PDS`
- Solution: `PDS.sln`
- Project: `src/PDS/PDS.csproj`
- Assembly and root namespace: `PDS`
- Application icon and startup animation resource names

## Important

No compiled installer is included in this source package. Build it with `BUILD_PDS.bat` on Windows after installing the .NET 9 SDK. Before every GitHub upload, inspect the changed files in GitHub Desktop and make sure no local configuration or secret file has been added.
