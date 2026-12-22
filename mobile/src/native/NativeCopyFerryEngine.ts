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

export type EngineState = {
  /** unpaired | connecting | connected | offline (SPEC section 6) */
  status: string;
  pcs: PcState[];
  /** LOCAL_NETWORK_DENIED | CERT_CHANGED | UPDATE_REQUIRED | UNPAIRED_BY_PC | PAIR_AGAIN, or empty. */
  error: string;
};

export interface Spec extends TurboModule {
  getState(): EngineState;
  /** Opens the Google code scanner and pairs. Resolves with the PC name; rejects with an error code. */
  scanAndPair(): Promise<string>;
  unpair(pcId: string): Promise<void>;
  /** Retry now; also re-checks permissions. */
  reconnect(): void;
  readonly onStateChanged: CodegenTypes.EventEmitter<EngineState>;
}

export default TurboModuleRegistry.getEnforcing<Spec>('CopyFerryEngine');
