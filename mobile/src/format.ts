// Numbers for transfer rows: "Sending · 64% · 320 MB of 500 MB · 24 MB/s · 8 s left".
import type {TransferState} from './native/NativeCopyFerryEngine';
import {errorText, t} from './strings';

export function size(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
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

export function transferTitle(tr: TransferState): string {
  return tr.fileCount === 1 ? tr.name : t('trFiles', {name: tr.name, count: String(tr.fileCount)});
}

export function transferStatus(tr: TransferState): string {
  switch (tr.state) {
    case 'waiting':
      return t('trWaiting');
    case 'transferring':
      return t(tr.incoming ? 'trReceiving' : 'trSending', {
        pct: String(percent(tr)),
        done: size(tr.done),
        total: size(tr.total),
        speed: tr.speed > 0 ? `${size(tr.speed)}/s` : '…',
        left: timeLeft(tr),
      });
    case 'done':
      return t(tr.incoming ? 'trReceived' : 'trSent', {total: size(tr.total)});
    case 'cancelled':
      return t('trCancelled');
    default:
      return t('trFailed', {reason: errorText(tr.error || 'FAILED', 'err_FAILED') ?? ''});
  }
}

export function ago(ms: number, now = Date.now()): string {
  const m = Math.floor((now - ms) / 60000);
  if (m < 1) return t('justNow');
  if (m < 60) return t('minutesAgo', {n: String(m)});
  return t('hoursAgo', {n: String(Math.floor(m / 60))});
}
