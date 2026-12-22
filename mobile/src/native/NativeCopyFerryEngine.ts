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

export type TransferState = {
  id: string;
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
};

export type ClipState = {
  id: string;
  /** Preview, cut at 2000 characters; copyClip copies the full text. */
  text: string;
  fromPc: boolean;
  /** Unix ms. */
  at: number;
};

/** A finished transfer (M-11), newest first. */
export type HistoryEntry = {
  id: string;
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
  /** Opens the system picker: any | photos | videos | media | documents | audio. Sends at once; resolves with the file count. */
  pickAndSend(kind: string): Promise<number>;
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
  /** This app's version, e.g. "1.0.0". */
  getVersion(): string;
  /** Asks GitHub for the latest release. Rejects OFFLINE. */
  checkUpdate(): Promise<UpdateInfo>;
  /** Downloads the release APK and opens Android's installer. Rejects INSTALL_NOT_ALLOWED (after opening that setting), OFFLINE or CORRUPT. */
  installUpdate(): Promise<void>;
  deleteClip(id: string): void;
  /** Retry now; also re-checks permissions. */
  reconnect(): void;
  readonly onStateChanged: CodegenTypes.EventEmitter<EngineState>;
}

export default TurboModuleRegistry.getEnforcing<Spec>('CopyFerryEngine');
