// M-13 Devices: unpair paired PCs, pair another.
import React from 'react';
import {Alert} from 'react-native';
import {Body, Button, Card, Row, Screen} from '../components/ui';
import {Engine, useEngine} from '../engine';
import type {RootProps} from '../navigation';
import {t} from '../strings';
import {useColors} from '../theme';

export function DevicesScreen({navigation}: RootProps<'Devices'>) {
  const c = useColors();
  const s = useEngine();

  const unpair = (id: string, name: string) =>
    Alert.alert(t('unpair'), t('unpairConfirm', {name}), [
      {text: t('cancel'), style: 'cancel'},
      {text: t('unpair'), style: 'destructive', onPress: () => Engine.unpair(id)},
    ]);

  return (
    <Screen>
      {s.pcs.length === 0 ? (
        <Body muted>{t('noPcs')}</Body>
      ) : (
        <Card>
          {s.pcs.map((pc, i) => (
            <Row
              key={pc.id}
              title={pc.name}
              last={i === s.pcs.length - 1}
              detail={pc.status === 'connected' ? t('connected') : pc.status === 'connecting' ? t('connecting') : t('offline')}
              detailColor={pc.status === 'connected' ? c.ok : c.muted}
              right={<Button title={t('unpair')} hint={pc.name} onPress={() => unpair(pc.id, pc.name)} />}
            />
          ))}
        </Card>
      )}
      <Button kind="primary" wide title={t('pairNewPc')} onPress={() => navigation.navigate('Pair')} />
    </Screen>
  );
}
