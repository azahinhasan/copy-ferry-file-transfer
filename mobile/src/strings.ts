// All UI text (SPEC section 13). A translation is a copy of `en` with the same keys.
const en = {
  appName: 'CopyFerry',
  tagline: 'Ferry files and clips across.',

  welcomeTitle: 'Send files to your PC',
  welcomeHint: 'Install CopyFerry on your PC and join the same Wi-Fi.',
  getStarted: 'Get started',

  permTitle: 'Allow access',
  permLocal: 'Local network',
  permLocalWhy: 'Required to find your PC',
  permNotif: 'Notifications',
  permNotifWhy: 'Transfer progress and quick actions',
  allow: 'Allow',
  allowed: 'Allowed',
  openSettings: 'Open settings',
  continue: 'Continue',

  pairTitle: 'Pair with your PC',
  pairHint: 'On the PC, open Devices, then Pair new device.',
  scanQr: 'Scan QR code',
  pairWaiting: 'Waiting for the PC to allow this phone…',
  typeAddress: 'No camera? Type the address shown on the PC',
  addressLabel: 'PC address',
  connect: 'Connect',
  compareTitle: 'Same code on your PC?',
  compareHint: 'Pair only if your PC shows exactly these 6 digits.',
  yesPair: 'Yes, pair',
  noCancel: 'No, cancel',

  home: 'Home',
  history: 'History',
  settings: 'Settings',
  connected: 'Connected',
  connecting: 'Connecting…',
  offline: 'Offline. Check the Wi-Fi.',
  sendFiles: 'Send files',
  sendClipboard: 'Send clipboard',
  sendHint: 'Files go straight to your PC',
  photos: 'Photos',
  videos: 'Videos',
  documents: 'Documents',
  audio: 'Audio',
  recent: 'Recent',
  clearFinished: 'Clear finished',
  savedTo: 'Received files are saved in Download/CopyFerry.',
  pickedSending: 'Sending {count} file(s)…',

  // Transfer rows (M-05, M-08). {pct} {done} {total} {speed} {left}
  trWaiting: 'Waiting…',
  trSending: 'Sending · {pct}% · {done} of {total} · {speed} · {left} left',
  trReceiving: 'Receiving · {pct}% · {done} of {total} · {speed} · {left} left',
  trSent: 'Sent · {total}',
  trReceived: 'Received · {total}',
  trCancelled: 'Cancelled',
  trFailed: 'Failed: {reason}',
  trFiles: '{name} · {count} files',

  // M-10 Clipboard
  clipboard: 'Clipboard',
  sendMyClipboard: 'Send my clipboard',
  clipHint: 'Text copied on your PC arrives here and on this phone\'s clipboard. To send from the phone, tap Send my clipboard, use Share, or pick Send to PC after selecting text.',
  clipEmpty: 'Nothing yet.',
  clipFromPc: 'From PC · {when}',
  clipSent: 'Sent to PC · {when}',
  clipCopied: 'Copied.',
  copy: 'Copy',
  delete: 'Delete',
  justNow: 'just now',
  minutesAgo: '{n} min ago',
  hoursAgo: '{n} h ago',
  res_SENT: 'Sent to your PC.',
  res_NOT_CONNECTED: 'Not connected. Check the Wi-Fi.',
  res_NOTHING_TO_SEND: 'The clipboard has no text to send.',
  tryAgain: 'Try again',
  notYet: 'This part of CopyFerry is not built yet.',

  devices: 'Devices',
  open: 'Open',
  unpair: 'Unpair',
  unpairConfirm: 'Unpair {name}? You will need to pair again to connect.',
  cancel: 'Cancel',
  pairNewPc: 'Pair new PC',
  noPcs: 'No paired PCs.',
  laterSettings: 'More settings arrive in a later version.',

  // Errors (SPEC section 17). Keys match engine error codes.
  err_PC_NOT_FOUND: "Can't find your PC. Check both are on the same Wi-Fi. Windows may also be blocking CopyFerry.",
  err_LOCAL_NETWORK_DENIED: 'CopyFerry needs local network access.',
  err_CERT_CHANGED: "This PC's identity changed. Pair again.",
  err_UPDATE_REQUIRED: 'Update CopyFerry. This phone and the PC use different versions.',
  err_UNPAIRED_BY_PC: 'The PC removed this phone. Pair again to connect.',
  err_PAIR_AGAIN: 'Pair this phone with your PC again.',
  err_TOKEN_INVALID: 'This code has expired or was already used. Show a new code on the PC.',
  err_PAIRING_REJECTED: 'The PC did not allow this phone.',
  err_NOT_A_COPYFERRY_CODE: 'That is not a CopyFerry code.',
  err_SCANNER_UNAVAILABLE: 'The QR scanner needs Google Play services. Type the PC address instead.',
  err_BAD_ADDRESS: 'Type the address shown on the PC, like 192.168.0.10.',
  err_PAIRING_CLOSED: 'On the PC, open Pair a phone first, then tap Connect again.',
  err_PAIRING_TAMPERED: 'Something on this network interfered with pairing. Try again on a network you trust.',
  err_TOO_MANY_ATTEMPTS: 'Too many tries. Wait a minute and try again.',
  err_NOT_CONNECTED: 'Not connected to your PC.',
  err_DISK_FULL: 'Not enough space. Free up some and retry.',
  err_FOLDER_NOT_WRITABLE: "Can't save the file. Check the storage.",
  err_CONNECTION_LOST: 'The connection dropped. Send again.',
  err_HASH_MISMATCH: 'The file arrived damaged. Send again.',
  err_SIZE_MISMATCH: 'The file arrived incomplete. Send again.',
  err_SOURCE_MISSING: 'The file is no longer available.',
  err_SOURCE_CHANGED: 'The file changed while sending. Send again.',
  err_NO_APP: 'No app on this phone opens this file.',
  err_NO_PICKER: 'No file picker found on this phone.',
  err_FAILED: 'Something went wrong. Try again.',
  err_default: 'Pairing failed. Try again.',
};

export type StringKey = keyof typeof en;

export function t(key: StringKey, vars?: Record<string, string>): string {
  return en[key].replace(/\{(\w+)\}/g, (_, k) => vars?.[k] ?? `{${k}}`);
}

/** Message for an engine or pairing error code; null when there is nothing to show (e.g. the user cancelled). */
export function errorText(code: string | null | undefined, fallback: StringKey = 'err_default'): string | null {
  if (!code || code === 'CANCELLED') return null;
  const key = `err_${code}` as StringKey;
  return key in en ? en[key] : en[fallback];
}
