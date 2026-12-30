# CopyFerry protocol v1

What the code actually does. SPEC.md sections 5 to 8 are the intent; this file adds the details both apps must agree on.
Example messages live in `shared/fixtures/` and are parsed by the desktop tests.

Status: QR and manual pairing and the control WebSocket are built (M1; manual pairing pulled forward from M7). Transfer endpoints arrive in M2/M3.

## Transport

- HTTPS and WebSocket on one port, default `47820`; if busy the PC takes the next free one up to `47829`. The QR code carries the port in use.
- TLS 1.2 or 1.3. The PC uses a self-signed ECDSA P-256 certificate made at first run.
- **Pinning:** the phone accepts the connection only when `fp` matches: lower-case hex SHA-256 of the certificate's DER bytes (64 characters). Never fall back to normal certificate checks.
- Tokens and secrets are 32 random bytes, sent as URL-safe base64 without padding (43 characters).

## Pairing (QR)

1. PC opens the pairing window and shows a QR code with:
   ```json
   {"v":1,"id":"<pcId>","name":"Office PC","hosts":["192.168.0.10"],"port":47820,"fp":"<hex sha256>","token":"<base64url>"}
   ```
   The token works once and expires after 120 s. See `shared/fixtures/http/pair-qr.json`.
2. Phone connects to a host from `hosts`, pins `fp`, and calls:

   `POST /v1/pair/start` with `{"token":"...","deviceId":"<phone id>","name":"Pixel 9","platform":"android"}`
   - `deviceId`: 1 to 64 characters of `A-Z a-z 0-9 - _`; the phone makes it once (a UUID) and keeps it.
   - `name` is trimmed to 32 characters, control characters removed.
   - `200 {"pairingId":"..."}`: token accepted and used up; the PC now shows the Allow dialog.
   - `401 {"code":"TOKEN_INVALID"}`: wrong, used or expired token.
   - `429`: more than 5 attempts a minute from one address.
3. Phone calls `POST /v1/pair/finish` with `{"pairingId":"..."}`. **This waits** until the PC user answers (up to 60 s), so set the HTTP timeout above 60 s.
   - `200 {"secret":"<base64url>","pcId":"...","name":"Office PC"}`: allowed. The phone stores `secret` encrypted with Android Keystore, plus `pcId`, `fp`, `hosts` and `port`.
   - `403 {"code":"PAIRING_REJECTED"}`: rejected or no answer in 60 s. Nothing is stored on either side.

The PC stores only the SHA-256 of the secret.

## Pairing (manual, no camera)

For phones that cannot scan (no camera, no Google Play services). Works only while the PC pairing window (D-04) is open, and uses it up like a QR token does.

1. D-04 shows the address to type: `192.168.0.10`, or `192.168.0.10:47821` when the port is not 47820.
2. Phone connects to it **without a pin** (there is no QR to pin from), notes the SHA-256 fingerprint of the certificate it sees, and calls:

   `POST /v1/pair/manual/start` with `{"deviceId":"...","name":"Pixel 9","platform":"android"}`
   - `200 {"pairingId":"...","commitment":"<hex SHA-256 of pcNonce>"}`
   - `409 {"code":"PAIRING_CLOSED"}`: the pairing window is not open.
   - `429`: shares the 5-a-minute limit with `/v1/pair/start`.
3. From here on the phone **pins the fingerprint it saw**. It sends 32 random bytes:

   `POST /v1/pair/manual/reveal` with `{"pairingId":"...","phoneNonce":"<base64url>"}`
   - `200 {"pcNonce":"<base64url>"}`. The PC now shows D-05 with the code.
   - `403 {"code":"PAIRING_REJECTED"}`: unknown, timed out, or already revealed.
4. Phone checks `SHA256(pcNonce) == commitment` (else `PAIRING_TAMPERED`) and shows M-04 with the code.
5. Both users compare. Phone "Yes, pair" calls `/v1/pair/finish` (same as QR, waits for Allow); "No, cancel" calls `POST /v1/pair/cancel` with `{"pairingId":"..."}` (`204`), which closes D-05.

**Code:** first 4 bytes of `SHA256(fp || pcNonce || phoneNonce)` as a big-endian unsigned integer, mod 1 000 000, 6 digits with leading zeros. `fp` is the 32 raw bytes of the certificate SHA-256, each side using the certificate it actually has or sees. Test vector: `shared/fixtures/pairing/manual-code.json`.

Why it is safe: a man in the middle shows each side a different certificate, so the codes differ. The PC commits to its nonce before seeing the phone's, and the phone sends its nonce before learning the PC's, so neither the middle nor either side can steer the code: a forced match is a 1 in 1 000 000 guess, once per pairing window.

## Authentication

Every request outside `/v1/pair/*` sends:

```
X-Device-Id: <deviceId>
Authorization: Bearer <secret>
```

Missing or wrong: `401 {"code":"UNAUTHORIZED"}`.

## Control WebSocket

`GET wss://<host>:<port>/v1/ws` with the two headers above.

- Messages are JSON text frames: `{"type":"...","id":"<uuid>","ts":<unix ms>,"data":{}}`. `data` is always an object.
- The PC sends `hello` first. The phone sends its own `hello` with `protocol: 1`.
- Either side may send `ping`; the other answers `pong`. The PC pings every 15 s and drops the connection when nothing has arrived for 35 s (two missed pings plus slack). The phone should do the same.
- One connection per device: a new one from the same device replaces the old.
- Messages larger than 2 MB close the connection (`1009`, `TOO_BIG`). Invalid JSON closes it (`1007`, `BAD_MESSAGE`).

Close reasons the PC uses:

| Close status | Reason | Meaning for the phone |
|---|---|---|
| 1008 | `UPDATE_REQUIRED` | `hello.protocol` major version differs. Show "Update CopyFerry". Do not reconnect. |
| 1000 | `UNPAIRED` | PC removed this device (sent after `device.unpair`). Delete the secret. Do not reconnect. |

A phone that sends `device.unpair` is removed from the PC at once and the connection closes.

## Discovery
Finds a paired PC again when its LAN address changed. Plain ASCII datagrams over UDP, no JSON:

| Datagram | Sent by | To | Meaning |
|---|---|---|---|
| `COPYFERRY?<pcId>` | Phone | Broadcast `255.255.255.255`, the PC's port (default 47820) | Where is this PC? |
| `COPYFERRY!<pcId>` | PC | The asking phone (unicast), or broadcast to port 47820 as an announcement | This PC is at the sender's address |

- The PC answers only a question that carries its own id, so it stays silent to devices that never paired with it.
- The PC announces itself when it starts, when its address changes, and when the user presses Reconnect.
- The phone asks when every known address has failed, and when the user taps Try again. On an answer for a PC that is not connected, it retries at once with the sender's address first.
- **Nothing here is trusted.** The address is only a hint where to open the control WebSocket; the certificate pin and the device secret are checked exactly as for any other address. A forged answer can only make one attempt fail.

## File transfers

All transfer endpoints need the authentication headers. A device sees only its own transfers (`404 NOT_FOUND` otherwise).
Every file is checked end to end with SHA-256; a file is only kept once the hashes match.

### Phone to PC

1. `POST /v1/transfers` `{"transferId":"<uuid>","files":[{"fileId":"f1","relativePath":"Camera/IMG_1.jpg","size":123,"mime":"image/jpeg"}]}`
   - `200 {"state":"accepted"}`. `507 DISK_FULL` when the save folder lacks the total size plus 64 MB,
     `507 FOLDER_NOT_WRITABLE` when it cannot be written, `400 BAD_OFFER` for an empty, malformed or repeated offer.
   - With *Accept files: Ask every time* on the PC, the response waits until the user answers (at most 60 s).
     `403 REJECTED` when they reject or do not answer. The phone allows 75 s for this response.
2. `PUT /v1/transfers/{id}/files/{fileId}` with the raw bytes as the body (`Content-Length` = `size`).
   `204` when stored. The PC writes to `<name>.<id8>.part` and hashes as it reads. A body longer or shorter than `size` fails
   the transfer with `SIZE_MISMATCH`; on any failure mid-stream the PC aborts the connection.
3. `POST /v1/transfers/{id}/complete` `{"files":[{"fileId":"f1","sha256":"<hex>"}]}`.
   The PC compares each hash with its own, then moves the part file to its final name (`200 {"state":"done"}`).
   `409 HASH_MISMATCH` deletes the part file.

`relativePath` is cleaned on the PC: `..`, `.`, invalid characters and reserved names are removed. The result always stays inside
the save folder (`Downloads\CopyFerry`). A name that already exists gets ` (1)`, ` (2)`… ("keep both").

### PC to phone

1. The PC sends `transfer.offer` over the WebSocket: `{"transferId":"<uuid>","files":[...same shape as above...]}`.
2. With *Accept files: Ask every time* on the phone, it asks first. On Reject, or no answer in 60 s, it sends
   `transfer.reject {"transferId","code":"REJECTED"}`.
   The phone checks its free space. When short it sends `transfer.reject {"transferId","code":"DISK_FULL"}`.
3. Otherwise, for each file, `GET /v1/transfers/{id}/files/{fileId}`. This streams the file with `Content-Length`.
   The PC hashes what it sends. The phone saves to `Download/CopyFerry/<relativePath>` through MediaStore (pending until done).
4. The phone posts `POST /v1/transfers/{id}/complete` with its hashes. The PC answers `200` when they match the hashes it sent,
   `409 HASH_MISMATCH` otherwise. The phone deletes the file on any failure.

No resume yet: a broken transfer fails and is sent again from the start (range requests are milestone M6).

### Ending a transfer early

Either side may send over the WebSocket:

| Message | Data | Meaning |
|---|---|---|
| `transfer.cancel` | `{"transferId"}` | The user cancelled. Stop and delete partial files. |
| `transfer.failed` | `{"transferId","code"}` | This side hit an error (`code` from the table below). |
| `transfer.reject` | `{"transferId","code"}` | The phone refused an offer (`DISK_FULL` or `REJECTED`). |

When the WebSocket drops, both sides fail active transfers with `CONNECTION_LOST`.

| Code | Meaning |
|---|---|
| `DISK_FULL` | Not enough free space on the receiver |
| `FOLDER_NOT_WRITABLE` | The save folder cannot be written |
| `CONNECTION_LOST` | The link dropped mid-transfer |
| `HASH_MISMATCH`, `SIZE_MISMATCH` | The received bytes differ from what was sent |
| `SOURCE_MISSING`, `SOURCE_CHANGED` | The sender's file vanished or changed while sending |
| `BAD_OFFER`, `NOT_FOUND` | Malformed offer; unknown transfer or file |
| `REJECTED` | The receiver's user rejected the files, or did not answer in 60 s |
| `CANCELLED` | Cancelled by a user |

## Clipboard

`clipboard.push` `{"text":"...","hash":"<hex SHA-256 of the UTF-8 text>","origin":"pc"|"phone"}`, either way over the WebSocket.

- Text only, at most 1 MB of UTF-8. Larger text is not sent.
- The receiver puts the text on its clipboard. It remembers the hash so that its own clipboard listener does not send it back.
- The PC sends every copy automatically unless sync is paused. It skips content that apps mark as private
  (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory` = 0, `Clipboard Viewer Ignore`).
- Android does not let background apps read the clipboard, so the phone sends only on a user action:
  *Send clipboard* (app or notification), Share → CopyFerry, or *Send to PC* in the text-selection menu.
  It skips clips marked `EXTRA_IS_SENSITIVE`.
- While sync is paused on the PC, it neither sends nor applies clips (a manual *Send current clipboard* still goes).
