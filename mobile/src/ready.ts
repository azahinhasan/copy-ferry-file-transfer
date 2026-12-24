// Ready to send (Settings, After adding files: Wait for Send): picked files wait here until Send. One shared list.
import {useSyncExternalStore} from 'react';
import type {PickedFile} from './native/NativeCopyFerryEngine';

let files: PickedFile[] = [];
const listeners = new Set<() => void>();

function set(next: PickedFile[]) {
  files = next;
  listeners.forEach(l => l());
}

/** Adds files picked again only once. */
export const addReady = (more: PickedFile[]) => set([...files, ...more.filter(m => !files.some(f => f.uri === m.uri))]);
export const removeReady = (uri: string) => set(files.filter(f => f.uri !== uri));
export const clearReady = () => set([]);

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

export const useReady = () => useSyncExternalStore(subscribe, () => files);
