import {errorText, t} from '../src/strings';

test('t fills variables', () => {
  expect(t('unpairTitle', {name: 'Office PC'})).toContain('Office PC');
});

test('every engine error code has a message; cancel shows nothing', () => {
  for (const code of ['PC_NOT_FOUND', 'LOCAL_NETWORK_DENIED', 'CERT_CHANGED', 'UPDATE_REQUIRED', 'UNPAIRED_BY_PC',
    'PAIR_AGAIN', 'TOKEN_INVALID', 'PAIRING_REJECTED', 'NOT_A_COPYFERRY_CODE', 'SCANNER_UNAVAILABLE', 'TOO_MANY_ATTEMPTS', 'REJECTED']) {
    expect(errorText(code)).not.toBe(errorText('SOMETHING_NEW'));
  }
  expect(errorText('CANCELLED')).toBeNull();
  expect(errorText('')).toBeNull();
});
