// Status lines for file rows (REDESIGN section 5): "Sending · 35 MB/s · 3 s left", "Sent · 10.5 MB", "Failed · tap to retry".
import type {HistoryEntry, TransferState} from './native/NativeCopyFerryEngine';
import {t} from './strings';

export function size(bytes: number): string {
  if (bytes < 1024) return `${Math.round(bytes)} B`;
  if (bytes < 1024 ** 2) return `${(bytes / 1024).toFixed(1).replace(/\.0$/, '')} KB`;
  if (bytes < 1024 ** 3) return `${(bytes / 1024 ** 2).toFixed(1).replace(/\.0$/, '')} MB`;
  return `${(bytes / 1024 ** 3).toFixed(2).replace(/\.?0+$/, '')} GB`;
}

export function percent(tr: TransferState): number {
  if (tr.total <= 0) return tr.state === 'done' ? 100 : 0;
  return Math.min(100, Math.floor((tr.done / tr.total) * 100));
}

function timeLeft(tr: TransferState): string {
  if (tr.speed < 1) return '…';
  const s = (tr.total - tr.done) / tr.speed;
  return s < 60 ? `${Math.ceil(s)} s` : `${Math.ceil(s / 60)} min`;
}

export function transferTitle(tr: {name: string; fileCount: number}): string {
  return tr.fileCount === 1 ? tr.name : t('trFiles', {name: tr.name, count: String(tr.fileCount)});
}

/** Only sent files can be retried from this phone; a retry starts from the device that sent them. */
const ended = (state: string, outgoing: boolean) =>
  t(state === 'failed' ? 'trFailed' : 'trCancelled') + (outgoing ? ` · ${t('tapRetry')}` : '');

export function transferStatus(tr: TransferState): string {
  switch (tr.state) {
    case 'waiting':
      return t(tr.asking ? 'trAsking' : 'trWaiting');
    case 'transferring':
      return t(tr.incoming ? 'trReceiving' : 'trSending', {speed: tr.speed > 0 ? `${size(tr.speed)}/s` : '…', left: timeLeft(tr)});
    case 'done':
      // speed is the average once done; a file too small to time gets none.
      return t(tr.incoming ? 'trReceived' : 'trSent', {total: size(tr.total)}) + (tr.speed > 0 ? ` · ${size(tr.speed)}/s` : '');
    default:
      return ended(tr.state, !tr.incoming);
  }
}

/** "Today", "Yesterday", or a short date. */
export function day(ms: number, now = Date.now()): string {
  const start = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const days = Math.round((start(new Date(now)) - start(new Date(ms))) / 86_400_000);
  if (days === 0) return t('today');
  if (days === 1) return t('yesterday');
  const d = new Date(ms);
  const sameYear = d.getFullYear() === new Date(now).getFullYear();
  return d.toLocaleDateString(undefined, sameYear ? {day: 'numeric', month: 'short'} : {day: 'numeric', month: 'short', year: 'numeric'});
}

const clock = (ms: number) => {
  const d = new Date(ms);
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
};

/** "Received · 2.4 MB", or with the time ("· 14:05") in History, where the day is the group heading. */
export function historyStatus(h: HistoryEntry, withTime = true): string {
  const what = h.state === 'done' ? t(h.outgoing ? 'trSent' : 'trReceived', {total: size(h.totalBytes)}) : ended(h.state, h.outgoing);
  return withTime ? `${what} · ${clock(h.finishedAt)}` : what;
}

export type RowState = 'running' | 'done' | 'failed';
/** What a file row shows, from a live transfer or a saved one. */
export type RowData = {id: string; name: string; count: number; outgoing: boolean; state: RowState; status: string; pct: number};

export function liveRow(tr: TransferState): RowData {
  const state: RowState = tr.state === 'waiting' || tr.state === 'transferring' ? 'running' : tr.state === 'done' ? 'done' : 'failed';
  return {id: tr.id, name: tr.name, count: tr.fileCount, outgoing: !tr.incoming, state, status: transferStatus(tr), pct: percent(tr)};
}

export function savedRow(h: HistoryEntry, withTime = true): RowData {
  return {id: h.id, name: h.name, count: h.fileCount, outgoing: h.outgoing, state: h.state === 'done' ? 'done' : 'failed', status: historyStatus(h, withTime), pct: 100};
}

export type HistoryFilter = 'all' | 'sent' | 'received' | 'failed';

/** Filters plus search by name. */
export function filterHistory(list: HistoryEntry[], filter: HistoryFilter, search: string): HistoryEntry[] {
  const q = search.trim().toLowerCase();
  return list.filter(h => {
    const keep =
      filter === 'sent' ? h.outgoing && h.state === 'done'
      : filter === 'received' ? !h.outgoing && h.state === 'done'
      : filter === 'failed' ? h.state === 'failed'
      : true;
    return keep && (q === '' || transferTitle(h).toLowerCase().includes(q));
  });
}

/** Newest first, in Today / Yesterday / date groups. */
export function byDay(list: HistoryEntry[], now = Date.now()): {title: string; data: HistoryEntry[]}[] {
  const groups: {title: string; data: HistoryEntry[]}[] = [];
  for (const h of list) {
    const title = day(h.finishedAt, now);
    if (groups.at(-1)?.title === title) groups.at(-1)!.data.push(h);
    else groups.push({title, data: [h]});
  }
  return groups;
}

export function ago(ms: number, now = Date.now()): string {
  const m = Math.floor((now - ms) / 60000);
  if (m < 1) return t('justNow');
  if (m < 60) return t('minutesAgo', {n: String(m)});
  return t('hoursAgo', {n: String(Math.floor(m / 60))});
}
