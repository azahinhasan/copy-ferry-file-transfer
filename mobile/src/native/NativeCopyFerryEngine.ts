// TurboModule contract with the Kotlin engine (android/.../engine). JS only shows state and sends commands.
import type {CodegenTypes, TurboModule} from 'react-native';
import {TurboModuleRegistry} from 'react-native';

export type PcState = {
  id: string;
  name: string;
  /** connected | connecting | offline */
  status: string;
  /** Unix ms, or -1 when never seen. */
  lastSeenAt: number;
};

/** A file picked for Ready to send: a content URI and its display name. */
export type PickedFile = {uri: string; name: string};

export type TransferState = {
  id: string;
  pcId: string;
  /** One file name, or the first folder name for several files. */
  name: string;
  incoming: boolean;
  fileCount: number;
  /** waiting | transferring | done | failed | cancelled */
  state: string;
  done: number;
  total: number;
  /** Bytes per second, smoothed; 0 before the first sample. */
  speed: number;
  /** Error code when failed, else empty. */
  error: string;
  canOpen: boolean;
  /** Accept files: Ask every time. An offer from the PC waits for answerOffer. */
  asking: boolean;
};

export type ClipState = {
  id: string;
  /** The PC it came from or was sent to; empty for older clips. */
  pcId: string;
  /** Preview, cut at 2000 characters; copyClip copies the full text. */
  text: string;
  fromPc: boolean;
  /** Unix ms. */
  at: number;
  /** Kept past the 1-day limit until deleted. */
  pinned: boolean;
};

/** A finished transfer (M-11), newest first. */
export type HistoryEntry = {
  id: string;
  pcId: string;
  /** One file name, or the first folder name for several files. */
  name: string;
  outgoing: boolean;
  /** done | failed | cancelled */
  state: string;
  fileCount: number;
  totalBytes: number;
  /** Error code when failed, else empty. */
  error: string;
  /** Unix ms. */
  finishedAt: number;
};

/** latest is "" when the repo has no release yet. */
export type UpdateInfo = {current: string; latest: string; newer: boolean};

export type EngineState = {
  /** unpaired | connecting | connected | offline (SPEC section 6) */
  status: string;
  pcs: PcState[];
  /** LOCAL_NETWORK_DENIED | CERT_CHANGED | UPDATE_REQUIRED | UNPAIRED_BY_PC | PAIR_AGAIN, or empty. */
  error: string;
  /** Newest first, at most 50. */
  transfers: TransferState[];
  /** Newest first, kept 1 day. */
  clips: ClipState[];
  /** Goes up when history changes; reload it with getHistory(). */
  historyVersion: number;
  /** Id of the PC sends go to: the one picked on the device chip, else the first connected. Empty with none paired. */
  active: string;
};

export interface Spec extends TurboModule {
  getState(): EngineState;
  /** Opens the Google code scanner and pairs. Resolves with the PC name; rejects with an error code. */
  scanAndPair(): Promise<string>;
  /** Manual pairing with the address D-04 shows. Resolves with the 6-digit code to compare; rejects with an error code. */
  startManualPair(address: string): Promise<string>;
  /** true when the codes match: waits for Allow and resolves with the PC name. false cancels and resolves with "". */
  confirmManualPair(accept: boolean): Promise<string>;
  unpair(pcId: string): Promise<void>;
  /** Opens the system picker: any | photos | videos | media | documents | audio. Sends at once when send is true; resolves with the picked files. */
  pickFiles(kind: string, send: boolean): Promise<PickedFile[]>;
  /** Sends files picked earlier (Ready to send). false when not connected or they cannot be read. */
  sendPicked(uris: string[]): boolean;
  cancelTransfer(id: string): void;
  clearFinished(): void;
  /** Opens a received file (or the Downloads list for several). */
  openTransfer(id: string): Promise<void>;
  /** Reads this phone's clipboard (the app has focus) and sends it. Resolves SENT, NOT_CONNECTED or NOTHING_TO_SEND. */
  sendClipboard(): Promise<string>;
  /** Up to 1000 entries, kept 30 days. */
  getHistory(): Promise<HistoryEntry[]>;
  /** Opens a received entry's file (or the Downloads list for several). Rejects MISSING when it was deleted. */
  openHistory(id: string): Promise<void>;
  /** Sends a failed or cancelled entry's files again. Resolves with how many could still be read; rejects NOT_CONNECTED. */
  retryTransfer(id: string): Promise<number>;
  /** Removes the entry only; files stay. */
  removeHistory(id: string): Promise<void>;
  clearHistory(): Promise<void>;
  copyClip(id: string): void;
  pinClip(id: string, pinned: boolean): void;
  /** Sends typed text like a copy. Resolves SENT, NOT_CONNECTED or NOTHING_TO_SEND. */
  sendText(text: string): string;
  /** Accept or Reject an offer that is asking. */
  answerOffer(id: string, accept: boolean): void;
  /** Opens Android's Downloads list (received files are in Download/CopyFerry). */
  openDownloads(): Promise<void>;
  /** theme, hideNames, acceptFiles, notifications, background, bootConnect, clipSync, parallel, afterAdding, activePc. */
  getSetting(key: string): string;
  setSetting(key: string, value: string): void;
  /** The app came to the front (true) or left it; stops the connection when background is off. */
  appVisible(visible: boolean): void;
  /** Light icons on the status and navigation bars for a dark theme, dark icons otherwise. */
  setBarsDark(dark: boolean): void;
  /** This app's version, e.g. "1.0.0". */
  getVersion(): string;
  /** Asks GitHub for the latest release. Rejects OFFLINE. */
  checkUpdate(): Promise<UpdateInfo>;
  /** Downloads the release APK and opens Android's installer. Rejects INSTALL_NOT_ALLOWED (after opening that setting), OFFLINE, CORRUPT or MISSING (no APK of that name in the release). */
  installUpdate(): Promise<void>;
  deleteClip(id: string): void;
  /** Retry now; also re-checks permissions. */
  reconnect(): void;
  readonly onStateChanged: CodegenTypes.EventEmitter<EngineState>;
}

export default TurboModuleRegistry.getEnforcing<Spec>('CopyFerryEngine');
