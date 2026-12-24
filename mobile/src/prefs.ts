// Settings the engine also reads (hide names, accept files, …), stored natively. One shared copy for all screens.
import {useCallback, useSyncExternalStore} from 'react';
import {Engine} from './engine';

export type PrefKey = 'hideNames' | 'acceptFiles' | 'notifications' | 'background' | 'bootConnect' | 'clipSync' | 'parallel' | 'afterAdding';

const listeners = new Set<() => void>();
const cache = new Map<PrefKey, string>();

function read(key: PrefKey): string {
  if (!cache.has(key)) cache.set(key, Engine.getSetting(key));
  return cache.get(key)!;
}

export function setPref(key: PrefKey, value: string) {
  Engine.setSetting(key, value);
  cache.set(key, value);
  listeners.forEach(l => l());
}

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

export function usePref(key: PrefKey): [string, (v: string) => void] {
  const value = useSyncExternalStore(subscribe, () => read(key));
  return [value, useCallback((v: string) => setPref(key, v), [key])];
}

/** An on/off setting as a boolean. */
export function useSwitch(key: PrefKey): [boolean, (on: boolean) => void] {
  const [v, set] = usePref(key);
  return [v === 'on', useCallback((on: boolean) => set(on ? 'on' : 'off'), [set])];
}
