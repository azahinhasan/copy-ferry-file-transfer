// M-12 Settings. Devices, Clipboard and Privacy for now; every other setting arrives in M7.
import React, {useState} from 'react';
import {Alert} from 'react-native';
import {useNavigation} from '@react-navigation/native';
import type {NativeStackNavigationProp} from '@react-navigation/native-stack';
import {Body, Button, Card, H2, Row, Screen} from '../components/ui';
import {Engine} from '../engine';
import type {RootStack} from '../navigation';
import {t} from '../strings';

export function SettingsScreen() {
  const navigation = useNavigation<NativeStackNavigationProp<RootStack>>();
  const [cleared, setCleared] = useState(false);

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
      <Body muted>{t('laterSettings')}</Body>
    </Screen>
  );
}
