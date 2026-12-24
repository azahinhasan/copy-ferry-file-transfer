// Saved transfers shared by Home (Recent) and History, plus rows removed with Undo still pending.
import {useEffect, useSyncExternalStore} from 'react';
import {ui} from './components/Overlay';
import {Engine, useEngine} from './engine';
import {liveRow, savedRow, type RowData} from './format';
import type {HistoryEntry, TransferState} from './native/NativeCopyFerryEngine';
import {errorText, t} from './strings';

const store = {list: null as HistoryEntry[] | null, version: -1, hidden: new Set<string>(), snap: 0};
const subs = new Set<() => void>();
const emit = () => {
  store.snap++;
  subs.forEach(f => f());
};
const subscribe = (f: () => void) => {
  subs.add(f);
  return () => subs.delete(f);
};

function load(version: number) {
  if (version === store.version) return;
  store.version = version;
  Engine.getHistory().then(
    list => {
      if (store.version !== version) return;
      store.list = list;
      emit();
    },
    () => {
      store.list ??= [];
      emit();
    },
  );
}

/** History newest first (null while loading); [hidden] says whether a row is waiting on Undo. */
export function useHistory(): {list: HistoryEntry[] | null; hidden: (id: string) => boolean} {
  const {historyVersion} = useEngine();
  useEffect(() => load(historyVersion), [historyVersion]);
  useSyncExternalStore(subscribe, () => store.snap);
  // Removed ids stay hidden: the reload after the delete can arrive a moment later.
  const hidden = (id: string) => store.hidden.has(id);
  return {list: store.list?.filter(h => !hidden(h.id)) ?? null, hidden};
}

/** Hides the row now and removes it for good when the Undo toast runs out. */
export function removeRow(id: string) {
  store.hidden.add(id);
  emit();
  ui.toast(t('removed'), {
    action: t('undo'),
    onAction: () => {
      store.hidden.delete(id);
      emit();
    },
    onExpired: () => Engine.removeHistory(id).catch(() => {}),
  });
}

/** Clear history, with Undo. [finished] are this session's ended transfers. Files stay where they are. */
/** Asks first, then clears every row that is not still moving (Settings and History). Files stay on disk. */
export async function confirmClearAll(transfers: TransferState[]) {
  if (await ui.confirm(t('clearTitle'), t('clearBody'), t('clearConfirm'), t('keepIt'))) {
    clearAll(transfers.filter(x => x.state !== 'waiting' && x.state !== 'transferring').map(x => x.id));
  }
}

export function clearAll(finished: string[]) {
  const ids = [...(store.list ?? []).map(h => h.id), ...finished].filter(id => !store.hidden.has(id));
  ids.forEach(id => store.hidden.add(id));
  emit();
  ui.toast(t('historyCleared'), {
    action: t('undo'),
    onAction: () => {
      ids.forEach(id => store.hidden.delete(id));
      emit();
    },
    onExpired: () => {
      Engine.clearFinished();
      Engine.clearHistory().catch(() => {});
    },
  });
}

/** Rows for Home: this session's transfers first, then saved ones, without removed rows. */
export function recentRows(transfers: TransferState[], list: HistoryEntry[] | null, hidden: (id: string) => boolean, max: number): RowData[] {
  const live = transfers.filter(x => !hidden(x.id)).map(liveRow);
  const ids = new Set(live.map(r => r.id));
  return [...live, ...(list ?? []).filter(h => !ids.has(h.id)).map(h => savedRow(h, false))].slice(0, max);
}

// Row actions take only the id, so rows can stay memoised.
function find(id: string): {name: string; count: number; outgoing: boolean; state: string} | null {
  const tr = Engine.getState().transfers.find(x => x.id === id);
  if (tr) return {name: tr.name, count: tr.fileCount, outgoing: !tr.incoming, state: tr.state};
  const h = store.list?.find(x => x.id === id);
  return h ? {name: h.name, count: h.fileCount, outgoing: h.outgoing, state: h.state} : null;
}

const fail = (e: any) => ui.toast(errorText(e?.code, 'err_FAILED') ?? t('err_FAILED'));

function sendAgain(id: string) {
  Engine.retryTransfer(id).then(
    n => (n > 0 ? ui.fly('send', 'out') : ui.toast(t('retryGone'))),
    (e: any) => ui.toast(t(e?.code === 'NOT_CONNECTED' ? 'res_NOT_CONNECTED' : 'err_FAILED')),
  );
}

/** Main action: open a received file, or send a failed or cancelled one again. */
export function rowPress(id: string) {
  const r = find(id);
  if (!r) return;
  if (r.state === 'done' && !r.outgoing) Engine.openHistory(id).catch(fail);
  else if ((r.state === 'failed' || r.state === 'cancelled') && r.outgoing) sendAgain(id);
}

export function rowMenu(id: string) {
  const r = find(id);
  if (!r) return;
  const first = r.outgoing ? {label: t('sendAgain'), onPress: () => sendAgain(id)}
    : r.state === 'done' ? {label: t('showInDownloads'), onPress: () => Engine.openDownloads().catch(fail)}
    : null; // nothing was saved
  ui.menu(Engine.getSetting('hideNames') === 'on' ? t('hiddenName') : r.name, [
    ...(first ? [first] : []),
    {label: t('removeHistory'), onPress: () => removeRow(id)},
  ]);
}

export function rowCancel(id: string) {
  const tr = Engine.getState().transfers.find(x => x.id === id);
  if (tr?.asking) Engine.answerOffer(id, false);
  else Engine.cancelTransfer(id);
}
