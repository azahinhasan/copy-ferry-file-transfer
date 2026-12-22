// M-05 Home, send / M-06 Home, offline. Sending arrives in M2, clipboard in M5.
import React from 'react';
import {Linking, View} from 'react-native';
import {Body, Button, Card, H2, Row, Screen} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {errorText, t} from '../strings';
import {useColors} from '../theme';

export function HomeScreen() {
  const c = useColors();
  const s = useEngine();
  const connected = s.status === 'connected';
  const message = errorText(s.error);

  return (
    <Screen>
      <H2>{t('appName')}</H2>
      <Card>
        {s.pcs.map((pc, i) => (
          <Row
            key={pc.id}
            title={pc.name}
            last={i === s.pcs.length - 1}
            detail={pc.status === 'connected' ? t('connected') : pc.status === 'connecting' ? t('connecting') : t('offline')}
            detailColor={pc.status === 'connected' ? c.ok : pc.status === 'offline' ? c.bad : c.muted}
          />
        ))}
      </Card>
      {message ? (
        <View accessibilityLiveRegion="polite" style={{gap: 8}}>
          <Body color={c.bad}>{message}</Body>
          {s.error === 'LOCAL_NETWORK_DENIED' ? <Button title={t('openSettings')} onPress={() => Linking.openSettings()} /> : null}
        </View>
      ) : null}
      {/* Send stays disabled until connected (M-06). Sending itself is built in M2. */}
      <Button kind="hero" title={t('sendFiles')} disabled />
      {connected ? <Button wide title={t('sendClipboard')} disabled /> : <Button wide title={t('tryAgain')} onPress={() => Engine.reconnect()} />}
    </Screen>
  );
}
