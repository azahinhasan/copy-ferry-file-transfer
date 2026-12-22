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
