// M-12 Settings. Devices, Clipboard and Privacy for now; every other setting arrives in M7.
import React, {useState} from 'react';
import {Alert} from 'react-native';
import {useNavigation} from '@react-navigation/native';
import type {NativeStackNavigationProp} from '@react-navigation/native-stack';
import {Body, Button, Card, H2, Row, Screen} from '../components/ui';
import {Engine} from '../engine';
import type {UpdateInfo} from '../native/NativeCopyFerryEngine';
import type {RootStack} from '../navigation';
import {t} from '../strings';

export function SettingsScreen() {
  const navigation = useNavigation<NativeStackNavigationProp<RootStack>>();
  const [cleared, setCleared] = useState(false);
  const [version] = useState(() => Engine.getVersion());
  const [update, setUpdate] = useState<UpdateInfo | null>(null);
  const [updateNote, setUpdateNote] = useState('');
  const [busy, setBusy] = useState(false);

  // First tap checks GitHub; once a newer release is found, the next tap downloads it and opens Android's installer.
  const onUpdate = async () => {
    setBusy(true);
    setUpdateNote(update?.newer ? t('downloadingUpdate') : t('checking'));
    try {
      if (!update?.newer) {
        const info = await Engine.checkUpdate();
        setUpdate(info);
        setUpdateNote(!info.latest ? t('noRelease') : info.newer ? t('updateReady', {v: info.latest}) : t('upToDate'));
      } else {
        await Engine.installUpdate();
        setUpdateNote(t('updateInstaller'));
      }
    } catch (e) {
      const code = (e as {code?: string}).code;
      setUpdateNote(code === 'CORRUPT' || code === 'INSTALL_NOT_ALLOWED' ? t(`upd_${code}`) : t('upd_OFFLINE'));
    } finally {
      setBusy(false);
    }
  };

  // Asks first (SPEC section 14). Files stay in Download/CopyFerry.
  const clearHistory = () =>
    Alert.alert(t('clearHistory'), t('clearHistoryConfirm'), [
      {text: t('cancel'), style: 'cancel'},
      {text: t('clearHistory'), style: 'destructive', onPress: () => Engine.clearHistory().then(() => setCleared(true))},
    ]);

  return (
    <Screen>
      <H2>{t('settings')}</H2>
      <Card>
        <Row title={t('devices')} right={<Button title={t('open')} hint={t('devices')} onPress={() => navigation.navigate('Devices')} />} />
        <Row title={t('clipboard')} last right={<Button title={t('open')} hint={t('clipboard')} onPress={() => navigation.navigate('Clipboard')} />} />
      </Card>
      <Body bold>{t('privacy')}</Body>
      <Card>
        <Row title={t('clearHistory')} detail={cleared ? t('historyCleared') : t('historyKept')} last
          right={<Button title={t('clearHistory')} onPress={clearHistory} />} />
      </Card>
      <Body bold>{t('updates')}</Body>
      <Card>
        <Row title={t('version', {v: version})} detail={updateNote || undefined} last
          right={<Button title={update?.newer ? t('updateTo', {v: update.latest}) : t('checkUpdates')} disabled={busy} onPress={onUpdate} />} />
      </Card>
      <Body muted>{t('laterSettings')}</Body>
    </Screen>
  );
}
