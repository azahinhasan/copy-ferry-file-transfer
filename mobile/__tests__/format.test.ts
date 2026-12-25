import {ago, byDay, filterHistory, historyStatus, percent, size, transferStatus, type HistoryFilter} from '../src/format';
import type {HistoryEntry, TransferState} from '../src/native/NativeCopyFerryEngine';

const tr = (p: Partial<TransferState>): TransferState => ({
  id: 't', pcId: 'pc', name: 'video.mp4', incoming: false, fileCount: 1, state: 'transferring',
  done: 0, total: 0, speed: 0, error: '', canOpen: false, asking: false, ...p,
});

test('sizes', () => {
  expect(size(0)).toBe('0 B');
  expect(size(1536)).toBe('1.5 KB');
  expect(size(1012.2075)).toBe('1012 B'); // speeds are fractional
  expect(size(500 * 1024 * 1024)).toBe('500 MB');
  expect(size(2 * 1024 ** 3)).toBe('2 GB');
});

test('progress line shows speed and time left', () => {
  const s = transferStatus(tr({done: 320 * 1024 ** 2, total: 500 * 1024 ** 2, speed: 24 * 1024 ** 2}));
  expect(s).toBe('Sending · 24 MB/s · 8 s left');
  expect(percent(tr({state: 'done'}))).toBe(100); // 0-byte file
});

test('failures explain themselves; ages count up', () => {
  expect(transferStatus(tr({state: 'done', total: 2048, speed: 1024}))).toBe('Sent · 2 KB · 1 KB/s');
  expect(transferStatus(tr({state: 'failed', error: 'DISK_FULL'}))).toBe('Failed · tap to retry');
  expect(transferStatus(tr({state: 'cancelled', incoming: true}))).toBe('Cancelled'); // only the sender can retry
  expect(transferStatus(tr({state: 'waiting', incoming: true, asking: true}))).toBe('Waiting for you to accept');
  expect(ago(Date.now() - 5 * 60000)).toBe('5 min ago');
});

describe('history', () => {
  const now = new Date(2026, 11, 22, 15, 0).getTime();
  const h = (p: Partial<HistoryEntry>): HistoryEntry => ({
    id: 'h', pcId: 'pc', name: 'report.pdf', outgoing: false, state: 'done', fileCount: 1, totalBytes: 2.4 * 1024 ** 2,
    error: '', finishedAt: now, ...p,
  });

  test('status line and day groups', () => {
    expect(historyStatus(h({}))).toBe('Received · 2.4 MB · 15:00');
    expect(historyStatus(h({state: 'failed', error: 'CONNECTION_LOST', outgoing: true}))).toBe('Failed · tap to retry · 15:00');
    const groups = byDay([h({id: 'a'}), h({id: 'b'}), h({id: 'c', finishedAt: new Date(2026, 11, 21, 23, 59).getTime()})], now);
    expect(groups.map(g => [g.title, g.data.length])).toEqual([['Today', 2], ['Yesterday', 1]]);
  });

  test('filters and search', () => {
    const list = [
      h({id: 'r'}),
      h({id: 's', outgoing: true, name: 'Camera', fileCount: 12}),
      h({id: 'f', outgoing: true, state: 'failed', name: 'backup.zip'}),
      h({id: 'c', outgoing: true, state: 'cancelled'}),
    ];
    const ids = (f: HistoryFilter, q = '') => filterHistory(list, f, q).map(x => x.id);
    expect(ids('all')).toEqual(['r', 's', 'f', 'c']);
    expect(ids('sent')).toEqual(['s']);
    expect(ids('received')).toEqual(['r']);
    expect(ids('failed')).toEqual(['f']);
    expect(ids('all', 'BACKUP')).toEqual(['f']);
    expect(ids('all', '12 items')).toEqual(['s']); // matches the shown title
  });
});
