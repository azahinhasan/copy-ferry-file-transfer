// M-03 Pair. QR only until M7 adds typing the PC address.
import React, {useState} from 'react';
import {ActivityIndicator, Linking, View} from 'react-native';
import {Body, Button, H2, Screen} from '../components/ui';
import {Engine} from '../engine';
import type {RootProps} from '../navigation';
import {errorText, t} from '../strings';
import {useColors} from '../theme';

export function PairScreen({navigation}: RootProps<'Pair' | 'FirstPair'>) {
  const c = useColors();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const scan = async () => {
    setError(null);
    setBusy(true);
    try {
      await Engine.scanAndPair();
      // First pairing swaps the whole stack to Main; pairing another PC returns to Devices.
      if (navigation.canGoBack()) navigation.goBack();
    } catch (e: any) {
      setError(e?.code ?? 'PAIRING_FAILED');
    } finally {
      setBusy(false);
    }
  };

  const message = errorText(error);
  return (
    <Screen>
      <H2>{t('pairTitle')}</H2>
      <Body muted>{t('pairHint')}</Body>
      <Button kind="hero" title={t('scanQr')} onPress={scan} disabled={busy} />
      {busy ? (
        <View style={{flexDirection: 'row', gap: 10, alignItems: 'center'}} accessibilityLiveRegion="polite">
          <ActivityIndicator color={c.primary} />
          <Body muted>{t('pairWaiting')}</Body>
        </View>
      ) : null}
      {message ? (
        <View accessibilityLiveRegion="polite" style={{gap: 8}}>
          <Body color={c.bad}>{message}</Body>
          {error === 'LOCAL_NETWORK_DENIED' ? <Button title={t('openSettings')} onPress={() => Linking.openSettings()} /> : null}
        </View>
      ) : null}
    </Screen>
  );
}
