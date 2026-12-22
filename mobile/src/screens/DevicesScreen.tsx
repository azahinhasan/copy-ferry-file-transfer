// Devices (from the chip): paired PCs with Unpair, then Pair new device.
import React from 'react';
import {StyleSheet, View} from 'react-native';
import {Icon} from '../components/Icon';
import {ui} from '../components/Overlay';
import {Button, Screen, SetRow, Title} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {ago} from '../format';
import type {RootProps} from '../navigation';
import type {PcState} from '../native/NativeCopyFerryEngine';
import {t} from '../strings';
import {radius, useColors} from '../theme';

const state = (pc: PcState) =>
  pc.status === 'connected' ? t('devConnected')
  : pc.status === 'connecting' ? t('connecting')
  : pc.lastSeenAt > 0 && Date.now() - pc.lastSeenAt < 86_400_000 ? t('devLastSeen', {when: ago(pc.lastSeenAt)})
  : t('devOffline');

export function DevicesScreen({navigation}: RootProps<'Devices'>) {
  const c = useColors();
  const s = useEngine();

  const unpair = async (pc: PcState) => {
    if (!(await ui.confirm(t('unpairTitle', {name: pc.name}), t('unpairBody'), t('unpair'), t('cancel')))) return;
    await Engine.unpair(pc.id).catch(() => {});
    ui.toast(t('unpaired', {name: pc.name}));
  };

  return (
    <Screen>
      <Title back={navigation.goBack}>{t('devices')}</Title>
      {s.pcs.map(pc => (
        <View key={pc.id} style={styles.row}>
          <View style={[styles.icon, {backgroundColor: c.tint}]}>
            <Icon name="pc" color={pc.status === 'connected' ? c.accent : c.muted} />
          </View>
          <View style={styles.flex}>
            <SetRow title={pc.name} hint={state(pc)} right={<Button kind="small" title={t('unpair')} hint={pc.name} onPress={() => unpair(pc)} />} />
          </View>
        </View>
      ))}
      <View style={styles.actions}>
        <Button kind="fill" icon="plus" title={t('pairNew')} onPress={() => navigation.navigate('Pair')} wide />
      </View>
    </Screen>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  row: {flexDirection: 'row', alignItems: 'center', gap: 12},
  icon: {width: 36, height: 36, borderRadius: radius, alignItems: 'center', justifyContent: 'center'},
  actions: {marginTop: 18},
});
