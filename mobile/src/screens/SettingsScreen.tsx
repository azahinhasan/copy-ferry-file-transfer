// M-12 Settings. Only the Devices row for now; every other setting arrives in M7.
import React from 'react';
import {useNavigation} from '@react-navigation/native';
import type {NativeStackNavigationProp} from '@react-navigation/native-stack';
import {Body, Button, Card, H2, Row, Screen} from '../components/ui';
import type {RootStack} from '../navigation';
import {t} from '../strings';

export function SettingsScreen() {
  const navigation = useNavigation<NativeStackNavigationProp<RootStack>>();
  return (
    <Screen>
      <H2>{t('settings')}</H2>
      <Card>
        <Row title={t('devices')} last right={<Button title={t('open')} hint={t('devices')} onPress={() => navigation.navigate('Devices')} />} />
      </Card>
      <Body muted>{t('laterSettings')}</Body>
    </Screen>
  );
}
