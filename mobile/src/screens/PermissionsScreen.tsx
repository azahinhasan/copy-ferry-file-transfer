// M-02 Permissions. One at a time, each with its reason; a denied one links to system settings.
import React, {useCallback, useEffect, useState} from 'react';
import {AppState, Linking} from 'react-native';
import {Button, Card, H2, Row, Screen} from '../components/ui';
import type {RootProps} from '../navigation';
import {checkPermission, requestPermission, type PermKind, type PermState} from '../permissions';
import {t} from '../strings';

export function PermissionsScreen({navigation}: RootProps<'Permissions'>) {
  const [local, setLocal] = useState<PermState>('denied');
  const [notif, setNotif] = useState<PermState>('denied');

  const refresh = useCallback(async () => {
    setLocal(await checkPermission('localNetwork'));
    setNotif(await checkPermission('notifications'));
  }, []);

  useEffect(() => {
    refresh();
    const sub = AppState.addEventListener('change', s => s === 'active' && refresh()); // back from settings
    return () => sub.remove();
  }, [refresh]);

  const action = (kind: PermKind, state: PermState, set: (s: PermState) => void) => {
    if (state === 'granted' || state === 'notNeeded') return <Button title={t('allowed')} disabled />;
    if (state === 'blocked') return <Button title={t('openSettings')} onPress={() => Linking.openSettings()} />;
    return <Button title={t('allow')} onPress={async () => set(await requestPermission(kind))} />;
  };

  const localOk = local === 'granted' || local === 'notNeeded';
  return (
    <Screen>
      <H2>{t('permTitle')}</H2>
      <Card>
        <Row title={t('permLocal')} detail={t('permLocalWhy')} right={action('localNetwork', local, setLocal)} />
        <Row title={t('permNotif')} detail={t('permNotifWhy')} right={action('notifications', notif, setNotif)} last />
      </Card>
      {/* Local network is required; notifications are optional. */}
      <Button kind="primary" wide title={t('continue')} disabled={!localOk} onPress={() => navigation.navigate('FirstPair')} />
    </Screen>
  );
}
