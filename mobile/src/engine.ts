import {useEffect, useState} from 'react';
import {AppState} from 'react-native';
import Engine, {type EngineState} from './native/NativeCopyFerryEngine';

export {Engine};

/** Live engine state. Re-checks permissions and retries when the app returns to the front. */
export function useEngine(): EngineState {
  const [state, setState] = useState<EngineState>(() => Engine.getState());
  useEffect(() => {
    const sub = Engine.onStateChanged(setState);
    const app = AppState.addEventListener('change', s => s === 'active' && Engine.reconnect());
    return () => {
      sub.remove();
      app.remove();
    };
  }, []);
  return state;
}
