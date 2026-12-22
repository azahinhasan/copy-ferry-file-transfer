// M-03 Pair: scan the QR code, or type the PC address. M-04 Compare code: manual pairing only.
import React, {useEffect, useRef, useState} from 'react';
import {ActivityIndicator, Linking, StyleSheet, Text, TextInput, View} from 'react-native';
import {Body, Button, H2, Screen} from '../components/ui';
import {Engine} from '../engine';
import type {RootProps} from '../navigation';
import {errorText, t} from '../strings';
import {minTarget, radius, useColors} from '../theme';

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
  const done = () => navigation.canGoBack() && navigation.goBack();

  const scan = () => run(async () => {
    await Engine.scanAndPair();
    done();
  });

  const connect = () => run(async () => {
    const shown = await Engine.startManualPair(address);
    comparing.current = true;
    setCode(shown);
  });

  const answer = (accept: boolean) => run(async () => {
    comparing.current = false;
    if (!accept) setCode(null);
    await Engine.confirmManualPair(accept);
    if (accept) done();
  });

  const message = errorText(error);
  const status = (
    <>
      {busy ? (
        <View style={styles.row} accessibilityLiveRegion="polite">
          <ActivityIndicator color={c.primary} />
          <Body muted>{t('pairWaiting')}</Body>
        </View>
      ) : null}
      {message ? (
        <View accessibilityLiveRegion="polite" style={styles.gap}>
          <Body color={c.bad}>{message}</Body>
          {error === 'LOCAL_NETWORK_DENIED' ? <Button title={t('openSettings')} onPress={() => Linking.openSettings()} /> : null}
        </View>
      ) : null}
    </>
  );

  if (code) {
    return (
      <Screen>
        <H2>{t('compareTitle')}</H2>
        <Text
          style={[styles.code, {color: c.text}]}
          accessibilityLabel={code.split('').join(' ')}
          accessibilityLiveRegion="polite">
          {`${code.slice(0, 3)} ${code.slice(3)}`}
        </Text>
        <Body muted>{t('compareHint')}</Body>
        <Button kind="primary" title={t('yesPair')} onPress={() => answer(true)} disabled={busy} />
        <Button title={t('noCancel')} onPress={() => answer(false)} disabled={busy} />
        {status}
      </Screen>
    );
  }

  return (
    <Screen>
      <H2>{t('pairTitle')}</H2>
      <Body muted>{t('pairHint')}</Body>
      <Button kind="hero" title={t('scanQr')} onPress={scan} disabled={busy} />

      <Body muted>{t('typeAddress')}</Body>
      <TextInput
        value={address}
        onChangeText={setAddress}
        placeholder="192.168.0.10"
        placeholderTextColor={c.muted}
        accessibilityLabel={t('addressLabel')}
        keyboardType="numbers-and-punctuation"
        autoCapitalize="none"
        autoCorrect={false}
        returnKeyType="go"
        onSubmitEditing={() => address.trim() && connect()}
        editable={!busy}
        style={[styles.input, {color: c.text, backgroundColor: c.surface, borderColor: c.line}]}
      />
      <Button title={t('connect')} onPress={connect} disabled={busy || !address.trim()} />
      {status}
    </Screen>
  );
}

const styles = StyleSheet.create({
  row: {flexDirection: 'row', gap: 10, alignItems: 'center'},
  gap: {gap: 8},
  code: {fontSize: 44, fontWeight: '700', letterSpacing: 4, textAlign: 'center', marginVertical: 12, fontVariant: ['tabular-nums']},
  input: {minHeight: minTarget, borderWidth: 1, borderRadius: radius.s, paddingHorizontal: 12, fontSize: 16},
});
