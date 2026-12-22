// Welcome. Shown until a PC is paired, and again after the PC removes this phone.
import React from 'react';
import {StyleSheet, Text, View} from 'react-native';
import {Icon, Mark} from '../components/Icon';
import {Button, Screen, Txt} from '../components/ui';
import {useEngine} from '../engine';
import type {RootProps} from '../navigation';
import {errorText, t} from '../strings';
import {type, useColors} from '../theme';

export function WelcomeScreen({navigation}: RootProps<'Welcome'>) {
  const c = useColors();
  const {error} = useEngine();
  const why = error === 'UNPAIRED_BY_PC' ? errorText(error) : null;
  return (
    <Screen>
      <View style={styles.top}>
        <Mark size={64} />
        <Text accessibilityRole="header" style={[type.huge, styles.title, {color: c.text}]}>
          {t('welcomeTitle')}<Text style={{color: c.accent}}>.</Text>
        </Text>
        <Txt style={styles.lead}>{t('tagline')}</Txt>
        <Txt muted>{t('welcomeHint')}</Txt>
        {why ? (
          <View style={styles.why} accessibilityLiveRegion="polite">
            <Icon name="warn" color={c.accent} />
            <Txt style={styles.flex}>{why}</Txt>
          </View>
        ) : null}
      </View>
      <Button kind="fill" wide title={t('getStarted')} onPress={() => navigation.navigate('Permissions')} />
    </Screen>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  top: {flex: 1, justifyContent: 'center', gap: 10, paddingVertical: 24},
  title: {fontSize: 46, lineHeight: 48, marginTop: 18},
  lead: {fontSize: 17},
  why: {flexDirection: 'row', gap: 10, alignItems: 'center', marginTop: 8},
});
