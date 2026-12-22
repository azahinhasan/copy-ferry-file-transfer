// M-11 History: built with transfers (M2 onwards).
import React from 'react';
import {Body, H2, Screen} from '../components/ui';
import {t} from '../strings';

export function HistoryScreen() {
  return (
    <Screen>
      <H2>{t('history')}</H2>
      <Body muted>{t('notYet')}</Body>
    </Screen>
  );
}
