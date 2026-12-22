# Copy Ferry

File transfer between desktop and mobile.

| Folder     | What it is                                  |
|------------|---------------------------------------------|
| `desktop/` | Desktop app, .NET 10 (WPF, Windows)         |
| `mobile/`  | Mobile app, React Native (Expo, TypeScript) |

## Requirements

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 20 or newer (with npm)
- To run the mobile app, one of:
  - the **Expo Go** app on your phone (phone and PC on the same Wi-Fi), or
  - an Android emulator (Android Studio) / iOS simulator (Xcode, macOS only)

## First-time setup

From the repo root:

```bash
npm run setup
```

This installs the root tools, the mobile app's packages and restores the .NET packages.
Run it again after pulling changes that touch `package.json` or a `.csproj`.

## Running

All commands run from the repo root.

**Both together** (output from each is prefixed with `[desktop]` / `[mobile]`; Ctrl+C stops both):

```bash
npm run dev
```

**Desktop only:**

```bash
npm run desktop
# or without npm:
dotnet run --project desktop/CopyFerry.App
```

The desktop app runs a local server on port 47820 (or the next free one up to 47829).
On first start Windows Firewall asks about it: allow **private networks** only, or the phone cannot connect.
Its data (database, TLS certificate) lives in `%LOCALAPPDATA%\CopyFerry`; delete that folder to start fresh.

**Mobile only:**

```bash
npm run mobile
# or:
cd mobile && npx expo start
```

When the Expo dev server starts, scan the QR code with Expo Go, or press `a` for Android / `i` for iOS.
In `npm run dev` the Expo keyboard shortcuts do not work, so scan the QR code, or run `npm run mobile`
in its own terminal if you need them.

## Building

```bash
dotnet build desktop/CopyFerry.slnx   # desktop
dotnet test desktop/CopyFerry.slnx    # desktop tests
cd mobile && npx tsc --noEmit         # mobile type check
```
