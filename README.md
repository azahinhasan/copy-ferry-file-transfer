# Copy Ferry File Transfer

Ferry files and clips across: LAN file and clipboard sharing between an Android phone and a Windows PC.
Product spec: [docs/SPEC.md](docs/SPEC.md). Wire protocol: [docs/PROTOCOL.md](docs/PROTOCOL.md).

![Copy Ferry File Transfer in the dark theme: the PC app and the phone app side by side](docs/screenshots/copyferry-dark.png)

![The same screens in the warm theme](docs/screenshots/copyferry-warm.png)

| Folder     | What it is                                                               |
|------------|--------------------------------------------------------------------------|
| `desktop/` | Windows app, .NET 10 WPF, with the local HTTPS/WebSocket server          |
| `mobile/`  | Android app, React Native 0.89 UI + Kotlin engine (`android/.../engine`) |
| `shared/`  | JSON fixtures both test suites read                                      |

## Requirements

- Windows 10 22H2 or 11
- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22.11 or newer (with npm)
- For Android: [Android Studio](https://developer.android.com/studio) with Android SDK 37 and JDK 17,
  `ANDROID_HOME` set, and a phone (USB debugging on) or an emulator. Use a real phone to test discovery on Wi-Fi.

## First-time setup

From the repo root:

```bash
npm run setup
```

This installs the root tools and the mobile app's packages, and restores the .NET packages.
Run it again after pulling changes that touch `package.json` or a `.csproj`.

## Running

All commands run from the repo root.

**Desktop + Metro together** (output prefixed `[desktop]` / `[mobile]`; Ctrl+C stops both):

```bash
npm run dev
```

Then, in a second terminal, build and install the Android app once (again after Kotlin or native changes):

```bash
npm run android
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
npm run mobile     # Metro, the JS dev server
npm run android    # build, install and open the app on the phone or emulator
```

### Android 17 and the debug build

The app targets Android 17 (API 37), where reaching the LAN needs the **local network** permission.
A debug build loads its JavaScript from Metro on the PC, so on Android 17 it asks for that permission at launch,
and if you deny it the app shows a blank screen. Two fixes for development:

- connect over USB and point the app at `localhost`: run `adb reverse tcp:8081 tcp:8081`,
  then in the app's dev menu choose *Change bundle location* and enter `localhost:8081`; or
- allow the permission when asked.

Release builds bundle the JavaScript and ask for the permission only on the Permissions screen.

### Pairing without a camera (emulators, debug builds only)

Emulators cannot scan the QR code. In a **debug** build you can hand the QR text to the app instead
(the QR JSON, URL-encoded):

```bash
adb shell am start -a android.intent.action.VIEW -d "copyferry-debug://pair?data=<url-encoded QR JSON>"
```

Release builds have neither this intent nor the code path.

Any build can also pair **by address**, with no camera: on the PC click *Pair a phone*, then on the phone type the
address shown under the QR code (on an emulator use `10.0.2.2`, plus `:port` if the PC shows one) and tap *Connect*.
Both screens show the same 6-digit code; tap *Yes, pair* on the phone and *Allow* on the PC.

## Using it

Once the phone shows **Connected**:

**Files, phone to PC.** On the phone's *Home* tab tap *Choose files* to open Android's picker; the files go at once.
You can also share from any app: Share → *Send to PC*. Files land in `Downloads\CopyFerry` on the PC.

**Files, PC to phone.** Drop files or folders anywhere on the PC window (it shows *Release to send*), or click *Choose files*.
The small menu beside it has *Choose folder*. Folders keep their structure. Files land in `Download/CopyFerry` on the phone,
with a notification you can tap to open.

Both sides show the newest rows under *Recent* with speed and time left, a cancel button while running, and a tick when done.
Tap a received file to open it, or a failed send to retry. The ⋮ menu has *Send again* or *Show in folder*, and
*Remove from history* (with *Undo*). Each file is checked with SHA-256 before it is kept.

**Accept files.** *Settings → Accept files* on either app: *Always* takes files at once; *Ask every time* shows
*Accept* / *Reject* first. No answer in 60 s counts as a rejection.

**Clipboard.** Text you copy on the PC appears on the phone's clipboard automatically (*Sync clipboard* turns this off).
Android does not let apps read the clipboard in the background, so from the phone send it yourself: *Send clipboard* on *Home*
or in the notification, type or paste on the *Clips* tab, Share → *Send to PC*, or *Send to PC* in the text selection menu.
Both apps list the last day's clips; tap one to copy it again. Pinned clips stay until you delete them.

**History.** Every finished, failed or cancelled transfer is listed on the *History* page of both apps for 30 days, grouped by
day. Filter by *Sent*, *Received* or *Failed*, or search by name. The eye button hides file names and clips (also
*Settings → Hide names*), handy when sharing your screen. *Settings → Transfer history → Clear* empties the list; the files stay.

**Appearance.** *Settings → Theme*: System, Light, Dark or Warm.

**Phone background.** *Stay connected in background* keeps receiving while the app is closed; *Connect after restart*
reconnects when the phone starts. Turn either off to save battery.

**Start with Windows.** *Settings → Start with Windows* (on by default for the installed exe). CopyFerry then opens minimised
when you sign in. Turn it off there at any time. Builds run from `bin\Debug` or `bin\Release` never turn it on by themselves.

**Updates.** *Settings → Updates → Check for updates* on either app looks at the latest
[GitHub release](https://github.com/azahinhasan/copy-ferry-file-transfer/releases/latest). If it is newer, the button becomes
*Update to x.y.z*:

- **PC:** downloads `CopyFerry.exe` next to the running one, swaps it in and restarts. A copy run from `bin\Debug` or
  `bin\Release` opens the release page instead.
- **Phone:** downloads `CopyFerry.apk` and opens Android's installer. The first time, Android asks you to allow this app to
  install apps; allow it, go back and tap *Update* again.

## Tests and builds

```bash
dotnet test desktop/CopyFerry.slnx                   # desktop unit + integration tests
cd mobile && npx tsc --noEmit && npx jest            # mobile type check and JS tests
cd mobile/android && ./gradlew testDebugUnitTest     # Kotlin engine unit tests
```

## Building installable files locally

Both build commands put their result in the **`installable/`** folder at the repo root (ignored by git), so the files are easy to find.

### Desktop: `CopyFerry.exe`

```bash
npm run build:desktop
```

This produces **`installable/CopyFerry.exe`**, a single self-contained file that includes the .NET runtime, so the target PC needs nothing installed. Copy it anywhere and double-click it. The first time it runs, Windows asks whether CopyFerry may use the network; allow **private networks**.

The same thing without npm:

```bash
dotnet publish desktop/CopyFerry.App -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o installable
```

For ARM PCs, use `-r win-arm64`. A real per-user installer (Start-menu entry, firewall rule, uninstaller) arrives in M8. Until then the exe is the whole app, and it keeps its data in `%LOCALAPPDATA%\CopyFerry`.

### Android: APK

```bash
npm run build:android          # Windows (runs gradlew.bat)
cd mobile/android && ./gradlew assembleRelease   # macOS / Linux (APK stays in the Gradle output folder)
```

This produces **`installable/CopyFerry.apk`** (copied from the Gradle output folder), which includes the JS bundle, so it runs without Metro. Install it on a USB-connected phone with:

```bash
adb install -r installable/CopyFerry.apk
```

or copy the file to the phone and open it (allow "install unknown apps"). Until M8 the release build is signed with the **debug key**. That's fine for your own devices, but Play Store uploads, and upgrades from a build signed with a different key, need a real signing key.

### Publishing an update

The apps read releases without signing in, so **the repo (or at least its releases) must be public**.

1. Raise the version in both apps: `<Version>` in `desktop/CopyFerry.App/CopyFerry.App.csproj` and `versionName` (plus
   `versionCode`) in `mobile/android/app/build.gradle`. Keep them the same, e.g. `1.0.1`.
2. Build both installable files (above).
3. On GitHub, create a release with the tag `v1.0.1` and attach `installable/CopyFerry.exe` and `installable/CopyFerry.apk`,
   with exactly those names. Leave it as a normal release, not a pre-release: the apps only see the latest one.

Phones only accept an APK signed with the same key as the installed app. Release builds use the debug key committed in
`mobile/android/app/debug.keystore`, so builds from any machine match. Switching to a real key later means one manual reinstall.
