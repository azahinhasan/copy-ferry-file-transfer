// M-01 Welcome. Shown until a PC is paired, and again after the PC removes this phone.
import React from 'react';
import {StyleSheet, View} from 'react-native';
import {Body, Button, H2, Screen} from '../components/ui';
import {useEngine} from '../engine';
import type {RootProps} from '../navigation';
import {errorText, t} from '../strings';
import {useColors} from '../theme';

export function WelcomeScreen({navigation}: RootProps<'Welcome'>) {
  const c = useColors();
  const {error} = useEngine();
  const why = error === 'UNPAIRED_BY_PC' ? errorText(error) : null;
  return (
    <Screen center>
      <View style={styles.text}>
        <H2 center>{t('welcomeTitle')}</H2>
        <Body bold center>{t('tagline')}</Body>
        <Body muted center>{t('welcomeHint')}</Body>
        {why ? <Body color={c.bad} center>{why}</Body> : null}
      </View>
      <Button kind="primary" wide title={t('getStarted')} onPress={() => navigation.navigate('Permissions')} />
    </Screen>
  );
}

const styles = StyleSheet.create({text: {gap: 10, marginBottom: 24}});
