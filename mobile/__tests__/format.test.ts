import {ago, percent, size, transferStatus} from '../src/format';
import type {TransferState} from '../src/native/NativeCopyFerryEngine';

const tr = (p: Partial<TransferState>): TransferState => ({
  id: 't', name: 'video.mp4', incoming: false, fileCount: 1, state: 'transferring',
  done: 0, total: 0, speed: 0, error: '', canOpen: false, ...p,
});

test('sizes', () => {
  expect(size(0)).toBe('0 B');
  expect(size(1536)).toBe('1.5 KB');
  expect(size(500 * 1024 * 1024)).toBe('500 MB');
  expect(size(2 * 1024 ** 3)).toBe('2 GB');
});

test('progress line matches M-08', () => {
  const s = transferStatus(tr({done: 320 * 1024 ** 2, total: 500 * 1024 ** 2, speed: 24 * 1024 ** 2}));
  expect(s).toBe('Sending · 64% · 320 MB of 500 MB · 24 MB/s · 8 s left');
  expect(percent(tr({state: 'done'}))).toBe(100); // 0-byte file
});

test('failures explain themselves; ages count up', () => {
  expect(transferStatus(tr({state: 'failed', error: 'DISK_FULL'}))).toContain('Not enough space');
  expect(transferStatus(tr({state: 'failed', error: 'SOMETHING_NEW'}))).toContain('Something went wrong'); // not a pairing message
  expect(ago(Date.now() - 5 * 60000)).toBe('5 min ago');
});
