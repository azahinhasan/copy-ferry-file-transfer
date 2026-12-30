import {useEffect, useState} from 'react';
import {AppState} from 'react-native';
import Engine, {type EngineState} from './native/NativeCopyFerryEngine';

export {Engine};

/** Live engine state. Re-checks permissions and retries when the app returns to the front. */
export function useEngine(): EngineState {
  const [state, setState] = useState<EngineState>(() => Engine.getState());
  useEffect(() => {
    const sub = Engine.onStateChanged(setState);
    setState(Engine.getState()); // a change between the first read and the subscription is not lost
    const app = AppState.addEventListener('change', s => s === 'active' && Engine.reconnect());
    return () => {
      sub.remove();
      app.remove();
    };
  }, []);
  return state;
}

/** The PC sends go to: the one picked on the device chip, else the first connected (the engine decides). */
export const activePc = (s: EngineState) => s.pcs.find(p => p.id === s.active) ?? s.pcs[0];
