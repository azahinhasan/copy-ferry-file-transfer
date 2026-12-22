// M-03 Pair: scan the QR code, or type the PC address. M-04 Compare code: manual pairing only.
import React, {useEffect, useRef, useState} from 'react';
import {ActivityIndicator, Linking, StyleSheet, Text, View} from 'react-native';
import {Icon, Mark} from '../components/Icon';
import {ui} from '../components/Overlay';
import {Button, Field, Screen, Title, Txt} from '../components/ui';
import {Engine} from '../engine';
import type {RootProps} from '../navigation';
import {errorText, t} from '../strings';
import {font, useColors} from '../theme';

export function PairScreen({navigation}: RootProps<'Pair' | 'FirstPair'>) {
  const c = useColors();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [address, setAddress] = useState('');
  const [code, setCode] = useState<string | null>(null);
  const comparing = useRef(false);

  // Leaving M-04 without answering closes the PC dialog too.
  useEffect(() => () => {
    if (comparing.current) Engine.confirmManualPair(false).catch(() => {});
  }, []);

  const run = async (work: () => Promise<void>) => {
    setError(null);
    setBusy(true);
    try {
      await work();
    } catch (e: any) {
      setCode(null);
      comparing.current = false;
      setError(e?.code ?? 'PAIRING_FAILED');
    } finally {
      setBusy(false);
    }
  };

  // First pairing swaps the whole stack to Main; pairing another PC returns to Devices.
  const done = (name: string) => {
    if (name) ui.toast(t('paired', {name}));
    if (navigation.canGoBack()) navigation.goBack();
  };
  const back = navigation.canGoBack() ? navigation.goBack : undefined;

  const scan = () => run(async () => {
    done(await Engine.scanAndPair());
  });

  const connect = () => run(async () => {
    const shown = await Engine.startManualPair(address);
    comparing.current = true;
    setCode(shown);
  });

  const answer = (accept: boolean) => run(async () => {
    comparing.current = false;
    if (!accept) setCode(null);
    const name = await Engine.confirmManualPair(accept);
    if (accept) done(name);
  });

  const message = errorText(error);
  const status = (
    <>
      {busy ? (
        <View style={styles.row} accessibilityLiveRegion="polite">
          <ActivityIndicator color={c.accent} />
          <Txt muted style={styles.flex}>{t('pairWaiting')}</Txt>
        </View>
      ) : null}
      {message ? (
        <View accessibilityLiveRegion="polite" style={styles.gap}>
          <View style={styles.row}>
            <Icon name="warn" color={c.accent} />
            <Txt style={styles.flex}>{message}</Txt>
          </View>
          {error === 'LOCAL_NETWORK_DENIED' ? <Button kind="small" title={t('openSettings')} onPress={() => Linking.openSettings()} /> : null}
        </View>
      ) : null}
    </>
  );

  if (code) {
    return (
      <Screen>
        <Title back={back}>{t('compareTitle')}</Title>
        <Text
          style={[font.heavy, styles.code, {color: c.text}]}
          accessibilityLabel={code.split('').join(' ')}
          accessibilityLiveRegion="polite">
          {`${code.slice(0, 3)} ${code.slice(3)}`}
        </Text>
        <Txt muted center>{t('compareHint')}</Txt>
        <View style={styles.gap}>
          <Button kind="fill" title={t('yesPair')} onPress={() => answer(true)} disabled={busy} wide />
          <Button title={t('noCancel')} onPress={() => answer(false)} disabled={busy} wide />
        </View>
        {status}
      </Screen>
    );
  }

  return (
    <Screen>
      <Title back={back}>{t('pairTitle')}</Title>
      {back ? null : <View style={styles.mark}><Mark size={56} /></View>}
      <Txt muted>{t('pairHint')}</Txt>
      <View style={styles.gap}>
        <Button kind="fill" icon="plus" title={t('scanQr')} onPress={scan} disabled={busy} wide />
      </View>

      <Txt muted style={styles.or}>{t('typeAddress')}</Txt>
      <View style={styles.row}>
      <Field
        label={t('addressLabel')}
        value={address}
        onChangeText={setAddress}
        placeholder="192.168.0.10"
        keyboardType="numbers-and-punctuation"
        autoCapitalize="none"
        autoCorrect={false}
        returnKeyType="go"
        onSubmitEditing={() => address.trim() && connect()}
        editable={!busy}
      />
      <Button title={t('connect')} onPress={connect} disabled={busy || !address.trim()} />
      </View>
      {status}
    </Screen>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  row: {flexDirection: 'row', gap: 10, alignItems: 'center', marginTop: 12},
  gap: {gap: 12, marginTop: 18},
  mark: {marginBottom: 18},
  or: {marginTop: 28},
  code: {fontSize: 52, letterSpacing: 4, textAlign: 'center', marginVertical: 18, fontVariant: ['tabular-nums']},
});
