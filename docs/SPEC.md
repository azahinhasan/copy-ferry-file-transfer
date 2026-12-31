# CopyFerry: product and build specification

Tagline: "Ferry files and clips across." UI reference: `docs/ui-reference.html` (screen IDs such as D-01 and M-01 match this file).

## 1. Goal
Move files and copied text between an Android phone and a Windows PC on the same local network, with no account, cloud or cable.

**Design rule (concept A, simplified sending):** one large "Send files" action on each home screen. With one connected device, never ask which device. No confirmation step between picking files and sending.

## 2. Scope
| In v1 | Later (do not build) |
|---|---|
| Android 10+ phone app | iOS app |
| Windows 10 22H2 and Windows 11 desktop app | macOS and Linux |
| Same Wi-Fi or LAN (including phone hotspot) | Bluetooth, internet relay |
| Files, folders (desktop to phone), text and links | Image clipboard, web client |
| Several paired devices; send to one at a time | Phone to phone, PC to PC |

## 3. Stack
| Part | Choice |
|---|---|
| Phone UI | React Native 0.89.x, TypeScript, New Architecture, React Navigation |
| Phone engine | Kotlin TurboModule: networking, TLS pinning, transfers, service, storage, clipboard |
| Android | minSdk 29, targetSdk 37 |
| Desktop | .NET 10 LTS, C#, WPF, MVVM (CommunityToolkit.Mvvm) |
| Local server | ASP.NET Core Kestrel inside the desktop process |
| Storage | SQLite (desktop); Room (Android, owned by the Kotlin engine) |

Check the latest patch versions and each third-party library's maintenance state before adding it.

**Rule:** the Kotlin engine must work with the React Native UI closed (share sheet, tile, notification, background receive). JavaScript only displays state and sends commands.

## 4. Repository layout
```
copyferry/
  CLAUDE.md
  docs/            SPEC.md, ui-reference.html, PROTOCOL.md (keep in step with code)
  desktop/
    CopyFerry.Core/    protocol, pairing, transfers, storage (no UI code)
    CopyFerry.Server/  Kestrel endpoints, WebSocket, mDNS
    CopyFerry.App/     WPF views and view models, tray, clipboard
    CopyFerry.Tests/
  mobile/
    src/           screens, components, theme, store, native bridge
    android/.../engine/   Kotlin: net, pairing, transfer, service, clipboard, db
  shared/fixtures/ JSON examples used by both test suites
```

## 5. Architecture
The PC is the only server. The phone is always the client, so it never opens a listening port.
- Control: one WebSocket `wss://host:47820/v1/ws` per paired phone.
- Data: HTTPS uploads and downloads on the same port.
- PC to phone files: PC sends an offer on the WebSocket, phone downloads.
- Phone to PC files: phone posts an offer, then uploads.

## 6. Discovery and connection
- Discovery is UDP broadcast on the LAN, not mDNS (docs/PROTOCOL.md, Discovery): the phone asks where its PC is and the PC answers; the PC also announces itself when it starts, when its address changes, and from Reconnect on the Send page.
- Phone connection order: discovery result, last working address, addresses from pairing. A discovered address is only a hint: the pinned certificate and device secret are checked as always.
- The phone asks again every time all known addresses fail, and from Try again. So a PC whose router gave it a new address is found without pairing again.
- Default port 47820. If busy, try 47821 to 47829 and advertise the chosen one.
- Ping every 15 s; dead after 2 missed. Reconnect after 1, 2, 4, 8, 16, then every 30 s, and at once on a network change.
- Installer adds a Windows Firewall inbound rule for **private networks only**.
- If broadcast is blocked (guest Wi-Fi, client isolation), discovery finds nothing; pairing again by typing the IP address still works.
- States: `unpaired`, `searching`, `connecting`, `connected`, `offline`.

## 7. Pairing and security
**QR pairing (primary).** D-04 shows JSON:
`{"v":1,"id":"<pcId>","name":"Office PC","hosts":["192.168.0.10"],"port":47820,"fp":"<sha256 of TLS cert>","token":"<random 32 bytes>"}`
The token works once and expires after 120 s. The phone pins `fp`, posts the token, the PC user clicks Allow (D-05), and the PC returns a 32-byte device secret.

**Manual pairing (no camera).** Only while the PC pairing window is open. Phone connects to the typed IP. Order: PC sends `SHA256(pcNonce)`; phone sends `phoneNonce`; PC reveals `pcNonce`; phone checks it against the commitment. Both show 6 digits derived from `SHA256(certFingerprint || pcNonce || phoneNonce)`, each using the certificate it actually sees. The user confirms on both sides.

Requirements:
- TLS 1.2 or higher; a self-signed certificate made at first run; key protected with Windows DPAPI.
- Every later request has `X-Device-Id` and `Authorization: Bearer <secret>`. PC stores only a hash; phone encrypts the secret with Android Keystore.
- Unpaired callers reach only pairing endpoints, rate limited to 5 attempts per minute.
- Unpair deletes the secret and closes the connection at once.
- Never log clipboard text, secrets or tokens.
- Sanitise file names: strip paths, `..`, reserved Windows names, control characters. Reject anything that resolves outside the save folder.
- Never open or run a received file automatically.

## 8. Protocol
JSON over WebSocket: `{"type":"...","id":"<uuid>","ts":<unix ms>,"data":{}}`

| Type | Direction | Data |
|---|---|---|
| `hello` | both | deviceId, name, appVersion, protocol, capabilities |
| `ping` / `pong` | both | none |
| `clipboard.push` | both | text, hash, origin |
| `transfer.offer` | PC to phone | transferId, files[{fileId, relativePath, size, mime}] |
| `transfer.accept` / `transfer.reject` | both | transferId, reason |
| `transfer.progress` | both | transferId, bytes, total |
| `transfer.cancel` | both | transferId |
| `transfer.done` / `transfer.failed` | both | transferId, code |
| `device.unpair` | both | none |

| Endpoint | Use |
|---|---|
| `POST /v1/pair/start`, `POST /v1/pair/finish` | Pairing |
| `POST /v1/transfers` | Phone offers files; returns accept state |
| `HEAD /v1/transfers/{id}/files/{fileId}` | Bytes already received (resume) |
| `PUT /v1/transfers/{id}/files/{fileId}` | Upload from `Content-Range` offset |
| `GET /v1/transfers/{id}/files/{fileId}` | Download with `Range` |
| `POST /v1/transfers/{id}/complete` | SHA-256 per file for verification |

Errors: `{"code":"DISK_FULL","message":"..."}`. Major version mismatch returns `UPDATE_REQUIRED`.

## 9. File transfer rules
- Stream with 256 KB buffers; never load a whole file into memory. No size limit beyond disk space.
- Write to `name.part`, verify SHA-256, then rename. Existing name: `name (1).ext` unless the setting says otherwise.
- Check free space before accepting.
- States: `queued`, `waiting`, `transferring`, `paused`, `verifying`, `done`, `failed`, `cancelled`.
- After a dropped connection keep the `.part` file 24 h and resume from its size. Retry 3 times, then offer Retry.
- Each picked or dropped file is its own transfer (a folder stays one transfer). The sender queues them in order and moves at most "Files at once" (1 to 4, default 2) at the same time: the PC holds back offers, the phone holds back uploads. Files within one transfer go in order.
- Progress updates at most 4 per second, with speed and time left.
- A folder is sent as files with relative paths.
- Sends go to the **active device**. With two or more paired devices, the device chip (desktop sidebar, phone Home) opens a list to pick it; the choice is saved (activeDevice on the PC, activePc on the phone). Until one is picked it is the first connected device. When the active device is offline nothing is sent elsewhere. Automatic clipboard sync still reaches every connected device; Send clipboard goes to the active one.
- Recent, History and Clipboard show only the active device: what was sent to it or came from it. Clips from automatic sync on the PC (sent to every phone), and phone clips saved before this change, show for every device.

## 10. Clipboard rules
- Plain text and links, up to 1 MB. Larger: offer to send it as a `.txt` file.
- **PC to phone:** WPF app uses `AddClipboardFormatListener`. Skip content marked `ExcludeClipboardContentFromMonitorProcessing` or `CanIncludeInClipboardHistory=0` (password managers). Phone writes it to its clipboard.
- **Phone to PC:** Android blocks background clipboard reads. Triggers: in-app button, notification action, Quick Settings tile, share sheet, "Send to PC" in the text selection menu (`PROCESS_TEXT`). Tile and notification open a transparent activity that reads only after it gains window focus, sends, then closes.
- Mark content as sensitive or skip it when Android's sensitive flag is set.
- Stop echo loops: remember the hash of the last text applied and never send it back.
- Offline: do not queue clipboard items. Show "Not connected".

## 11. Android platform rules
- Background connection: foreground service of type `connectedDevice`. Do **not** use `dataSync`, which is time limited since Android 15.
- Declare and request `ACCESS_LOCAL_NETWORK` (required when targeting SDK 37). Request it before discovery; if denied, show M-02 with a button to system settings.
- Other permissions: `INTERNET`, `ACCESS_NETWORK_STATE`, `CHANGE_NETWORK_STATE`, `CHANGE_WIFI_MULTICAST_STATE`, `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_CONNECTED_DEVICE`, `POST_NOTIFICATIONS`, `RECEIVE_BOOT_COMPLETED`.
- QR: Google code scanner, so no camera permission. Without Google Play services, use manual pairing.
- Files: pick with the system picker; save through MediaStore to `Download/CopyFerry`, or a folder chosen with the Storage Access Framework. No broad storage permission.
- Share target: `SEND` and `SEND_MULTIPLE`, any type.
- Handle battery optimisation: explain, link to settings, never force it.

## 12. Windows rules
- Single instance; a second launch passes its arguments through a named pipe.
- Tray icon with menu (D-11). Closing the window hides to tray, with a one-time notice.
- Explorer right-click entry "Send with Copy Ferry" for files and folders (per-user registry verb; on Windows 11 under "Show more options"). With several paired devices it is a submenu, one entry per device. Each picked item starts `CopyFerry.exe --send "<deviceId>" "<path>"` (empty id: the active device); the running app collects them and sends them as one pick. Not connected, or After adding files is Wait for Send: they go to Ready to send and the window opens.
- Toast notifications for incoming files, finished transfers and pairing.
- Data in `%LOCALAPPDATA%\CopyFerry`; files default to `Downloads\CopyFerry`.
- Installer: per user, with one elevation step for the firewall rule. Sign it before public release.

## 13. Screens
| ID | Desktop | ID | Android |
|---|---|---|---|
| D-01 | Home, send | M-01 | Welcome |
| D-02 | No device paired | M-02 | Permissions |
| D-03 | Dragging files over | M-03 | Pair: scan or type IP |
| D-04 | Pair with QR | M-04 | Compare code |
| D-05 | Allow new device | M-05 | Home, send |
| D-06 | Clipboard | M-06 | Home, offline |
| D-07 | History | M-07 | Choose device (2 or more online) |
| D-08 | Settings | M-08 | Transfer progress |
| D-09 | Devices | M-09 | Incoming files |
| D-10 | Incoming files | M-10 | Clipboard |
| D-11 | Tray menu | M-11 | History |
| | | M-12 | Settings |
| | | M-13 | Devices |
| | | M-14 | Notification and quick tile |

Every list needs empty, loading and error states. Theme follows the system (light and dark). Support keyboard use, screen readers, 44 px targets and font scaling. Put all UI text in resource files (English first, Bangla ready).

## 14. Settings

### Desktop settings
| Section | Setting | Key | Default | Options |
|---|---|---|---|---|
| General | Device name | deviceName | PC name | 1 to 32 characters |
| General | Start with Windows | startWithWindows | On | On, Off |
| General | Show in the right-click menu | sendMenu | On | On, Off |
| General | Close button | closeToTray | Keep in tray | Keep in tray, Quit |
| General | Theme | theme | System | System, Light, Dark |
| General | Language | language | English | English |
| Files | Save received files to | saveFolder | Downloads\CopyFerry | Folder |
| Files | Accept files from paired devices | autoAccept | Always | Always, Ask, Ask above 500 MB |
| Files | If a file name exists | nameConflict | Keep both | Keep both, Replace, Ask |
| Files | After adding files | afterAdding | Send right away | Send right away, Wait for Send (picked or dropped files wait in a Ready to send list with Send and Clear) |
| Files | Files at once | parallel | 2 | 1, 2, 3, 4 |
| Files | Add Send to menu in Explorer | explorerSendTo | On | On, Off |
| Clipboard | Sync clipboard | clipboardEnabled | On | On, Off |
| Clipboard | Send copies to phone | clipboardSend | Automatically | Automatically, Only when I click |
| Clipboard | Apply text from phone | clipboardApply | Automatically | Automatically, Show only |
| Clipboard | Keep clipboard history | clipboardHistory | 1 day | Off, 1 day, 7 days, 30 days |
| Notifications | Incoming and finished files | notifyFiles | On | On, Off |
| Notifications | Clipboard received | notifyClipboard | Off | On, Off |
| Network | Port | port | 47820 | 1024 to 65535 |
| Network | Visible on the network | discoverable | On | On, Off |
| Privacy | Keep transfer history | historyDays | 30 days | Off, 7 days, 30 days, Forever |
| Privacy | Clear history | clearHistory | Button | Asks to confirm |
| About | Version, licences, logs | about | Button | Export logs without private content |

### Android settings
| Section | Setting | Key | Default | Options |
|---|---|---|---|---|
| General | Device name | deviceName | Phone model | 1 to 32 characters |
| General | Theme | theme | System | System, Light, Dark |
| General | Language | language | English | English |
| Connection | Stay connected in background | keepConnected | On | On, Off |
| Connection | Connect after restart | startOnBoot | On | On, Off |
| Connection | Battery optimisation | battery | Button | Opens system settings |
| Files | Save received files to | saveFolder | Download/CopyFerry | Folder |
| Files | Accept files from paired PCs | autoAccept | Always | Always, Ask, Ask above 500 MB |
| Files | If a file name exists | nameConflict | Keep both | Keep both, Replace, Ask |
| Files | After adding files | afterAdding | Send right away | Send right away, Wait for Send (picked or dropped files wait in a Ready to send list with Send and Clear) |
| Files | Files at once | parallel | 2 | 1, 2, 3, 4 |
| Clipboard | Sync clipboard | clipboardEnabled | On | On, Off |
| Clipboard | Apply text from PC | clipboardApply | Automatically | Automatically, Show only |
| Clipboard | Keep clipboard history | clipboardHistory | 1 day | Off, 1 day, 7 days, 30 days |
| Notifications | Incoming and finished files | notifyFiles | On | On, Off |
| Notifications | Show Send clipboard action | notifyAction | On | On, Off |
| Privacy | Keep transfer history | historyDays | 30 days | Off, 7 days, 30 days, Forever |
| Privacy | Clear history | clearHistory | Button | Asks to confirm |
| About | Version, licences, logs | about | Button | Export logs without private content |

History has a Clear all button that asks first, like Clear history in Settings. Turning off clipboard sync stops both directions for that device. Turning history off deletes stored entries.

## 15. Data model
| Table | Fields |
|---|---|
| devices | id, name, platform, secret (hash on PC, encrypted on phone), certFingerprint, hosts, pairedAt, lastSeenAt |
| transfers | id, deviceId, direction, state, totalBytes, doneBytes, errorCode, createdAt, finishedAt |
| transfer_files | id, transferId, relativePath, size, mime, localPath, sha256, state |
| clipboard_items | id, deviceId, direction, text, hash, createdAt |
| settings | key, value |

## 16. Use cases
| ID | Use case | Done when |
|---|---|---|
| UC-01 | First run | PC shows D-02; phone goes M-01, M-02, M-03 |
| UC-02 | Pair by QR | Both show connected within 10 s of Allow |
| UC-03 | Pair by IP | Wrong or rejected code stores nothing |
| UC-04 | Reconnect | Connected again within 10 s after Wi-Fi returns or an app restarts |
| UC-05 | PC sends by drag and drop | Dropping on the window starts the transfer with no extra click |
| UC-06 | PC sends by picker or Send to menu | Same result as UC-05 |
| UC-07 | PC sends a folder | Folder structure is kept on the phone |
| UC-08 | Phone sends from app | Send files, pick, transfer starts |
| UC-09 | Phone sends from share sheet | Works with the app closed |
| UC-10 | Receive in background | File saved and notification opens it |
| UC-11 | Ask before accepting | Reject writes nothing; no answer in 60 s rejects |
| UC-12 | Cancel | Both sides show cancelled; `.part` removed |
| UC-13 | Resume | 2 GB transfer survives a 30 s Wi-Fi drop with a matching hash |
| UC-14 | Copy on PC, paste on phone | Text arrives within 2 s |
| UC-15 | Send phone clipboard | Works from button, tile, notification and text selection menu |
| UC-16 | Password manager copy | Excluded content is never sent |
| UC-17 | History | Open file, show in folder, send again, delete |
| UC-18 | Several devices | Picker appears only when 2 or more are online |
| UC-19 | Rename or unpair | Unpaired device is refused immediately |
| UC-20 | Change settings | Applies without restart and persists |
| UC-21 | Update mismatch | Clear "Update CopyFerry" message |

## 17. Errors
| Case | Message and action |
|---|---|
| Different network | "Can't find your PC. Check both are on the same Wi-Fi." Retry, Enter IP |
| Firewall or public network | "Windows may be blocking CopyFerry." Open network help |
| Local network permission denied | "CopyFerry needs local network access." Open settings |
| Disk full | "Not enough space. Free up X and retry." |
| Source file moved or deleted | "File is no longer available." |
| Folder not writable | "Can't save here. Choose another folder." |
| Certificate changed | Block the connection. "This PC's identity changed. Pair again." |
| PC asleep | Show offline; reconnect automatically. Keep the PC awake during a transfer only |

## 18. Milestones
| # | Deliver | Done when |
|---|---|---|
| M0 | Projects, theme tokens, CI builds, fixtures | Both apps launch |
| M1 | Server, certificate, QR pairing, WebSocket | UC-02, UC-04 |
| M2 | Phone to PC files | UC-08 |
| M3 | PC to phone files | UC-05, UC-10 |
| M4 | Share sheet, Send to, folders, tray | UC-06, UC-07, UC-09 |
| M5 | Clipboard | UC-14 to UC-16 |
| M6 | Resume, cancel, verify, errors | UC-11 to UC-13 |
| M7 | All settings, history, devices, mDNS (manual pairing was built early, with M1) | Remaining use cases |
| M8 | Accessibility, installer, signed APK, README | Full test pass |

Built ahead of order: M2, M3 and M5, plus parts of M4 (share sheet, Send to PC text action, folders), M6 (cancel, verify, error codes; not resume) and M7 (Start with Windows).

Until M7, the phone connects with the addresses in the QR code.

## 19. Testing
- Unit: protocol parsing against `shared/fixtures`, file name sanitising, resume offsets, echo prevention, pairing code.
- Integration: a test client against the real Kestrel server, including wrong secret, expired token and path traversal.
- Manual on a real phone (emulators do not reproduce LAN discovery well): Android 10, 14, 15 and 17; home Wi-Fi, phone hotspot, guest network; 0-byte file, 2 GB file, 500 small files, Bangla file names.
- Performance target: at least 20 MB/s on a good 5 GHz network; memory under 200 MB during a 2 GB transfer.
