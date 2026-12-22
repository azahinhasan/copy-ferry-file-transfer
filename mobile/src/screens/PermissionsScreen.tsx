// Permissions. One row each with its reason; a denied one links to system settings.
import React, {useCallback, useEffect, useState} from 'react';
import {AppState, Linking, StyleSheet, View} from 'react-native';
import {Button, Screen, SetRow, Title} from '../components/ui';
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
    if (state === 'granted' || state === 'notNeeded') return <Button kind="small" title={t('allowed')} disabled />;
    if (state === 'blocked') return <Button kind="small" title={t('openSettings')} onPress={() => Linking.openSettings()} />;
    return <Button kind="small" title={t('allow')} onPress={async () => set(await requestPermission(kind))} />;
  };

  const localOk = local === 'granted' || local === 'notNeeded';
  return (
    <Screen>
      <Title back={navigation.goBack}>{t('permTitle')}</Title>
      <SetRow title={t('permLocal')} hint={t('permLocalWhy')} right={action('localNetwork', local, setLocal)} />
      <SetRow title={t('permNotif')} hint={t('permNotifWhy')} right={action('notifications', notif, setNotif)} />
      {/* Local network is required; notifications are optional. */}
      <View style={styles.next}>
        <Button kind="fill" wide title={t('continue')} disabled={!localOk} onPress={() => navigation.navigate('FirstPair')} />
      </View>
    </Screen>
  );
}

const styles = StyleSheet.create({next: {marginTop: 24}});
