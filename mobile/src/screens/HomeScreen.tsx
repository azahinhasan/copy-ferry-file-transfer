// Home: "Send anything." headline, the PC chip, Choose files / Send clipboard, then Recent (4 rows).
import React, {useCallback, useEffect, useRef} from 'react';
import {Linking, StyleSheet, Text, View} from 'react-native';
import {LayoutAnimationConfig} from 'react-native-reanimated';
import {FileRow} from '../components/FileRow';
import {Icon, kindOf} from '../components/Icon';
import {setFlyTarget, ui} from '../components/Overlay';
import {Button, Chip, Empty, IconButton, Screen, Section, Txt} from '../components/ui';
import {activePc, Engine, useEngine} from '../engine';
import {recentRows, rowCancel, rowMenu, rowPress, useHistory} from '../history';
import {usePref, useSwitch} from '../prefs';
import {addReady, clearReady, removeReady, useReady} from '../ready';
import {errorText, t, type StringKey} from '../strings';
import {type, useColors} from '../theme';

export function HomeScreen() {
  const s = useEngine();
  const {list, hidden} = useHistory();
  const [hide] = useSwitch('hideNames');
  const [after] = usePref('afterAdding');
  const ready = useReady();
  const c = useColors();
  const target = activePc(s);
  const connected = target?.status === 'connected';
  const pc = target?.name ?? '';
  const problem = errorText(s.error);
  // Only the active PC: what was sent to it or came from it.
  const rows = recentRows(s.transfers.filter(x => x.pcId === s.active), list?.filter(h => h.pcId === s.active) ?? null, hidden, 4);

  // Sent files fly to the chip.
  const chip = useRef<React.ComponentRef<typeof View>>(null);
  const measure = useCallback(() => chip.current?.measureInWindow((x, y, w, h) => setFlyTarget({x: x + 28, y: y + h / 2})), []);
  useEffect(() => () => setFlyTarget(null), []);

  const pick = async () => {
    try {
      // Wait for Send: picked files go to Ready to send instead of out at once.
      const review = after === 'review';
      const picked = await Engine.pickFiles('any', !review);
      if (review) addReady(picked);
      else if (picked.length > 0) ui.fly(kindOf(picked[0].name, picked.length), 'out');
    } catch (e: any) {
      const text = errorText(e?.code ?? 'FAILED', 'err_FAILED');
      if (text) ui.toast(text);
    }
  };

  const sendReady = () => {
    if (!Engine.sendPicked(ready.map(f => f.uri))) return ui.toast(t('res_NOT_CONNECTED'));
    ui.fly(kindOf(ready[0].name, ready.length), 'out');
    clearReady();
  };

  const sendClipboard = async () => {
    const r = await Engine.sendClipboard();
    if (r === 'SENT') ui.fly('clip', 'out');
    ui.toast(t(`res_${r}` as StringKey, {pc}));
  };

  return (
    <Screen>
      <Headline />
      <View ref={chip} onLayout={measure} collapsable={false}>
        <Chip />
      </View>
      <View style={styles.actions}>
        <Button kind="fill" icon="plus" title={t('chooseFiles')} disabled={!connected} onPress={pick} wide />
        <Button icon="clip" title={t('sendClipboard')} disabled={!connected} onPress={sendClipboard} wide />
      </View>
      {!connected && target?.status !== 'connecting' ? (
        <View style={styles.offline} accessibilityLiveRegion="polite">
          <Txt muted style={styles.flex}>{problem ?? t('pcOffline')}</Txt>
          {s.error === 'LOCAL_NETWORK_DENIED' ? (
            <Button kind="small" title={t('openSettings')} onPress={() => Linking.openSettings()} />
          ) : (
            <Button kind="small" title={t('tryAgain')} onPress={() => Engine.reconnect()} />
          )}
        </View>
      ) : null}

      {ready.length > 0 ? (
        <>
          <Section>{t('ready')}</Section>
          {ready.map(f => (
            <View key={f.uri} style={[styles.ready, {borderBottomColor: c.line}]}>
              <Icon name={kindOf(f.name)} color={c.muted} />
              <Txt lines={1} muted={hide} style={styles.flex}>{hide ? t('hiddenName') : f.name}</Txt>
              <IconButton name="x" label={t('removeReady', {name: hide ? t('hiddenName') : f.name})} onPress={() => removeReady(f.uri)} />
            </View>
          ))}
          <View style={[styles.actions, styles.readyActions]}>
            <Button kind="fill" icon="send" title={ready.length === 1 ? t('sendReadyOne') : t('sendReady', {count: String(ready.length)})}
              disabled={!connected} onPress={sendReady} wide />
            <Button title={t('clearReady')} onPress={clearReady} wide />
          </View>
        </>
      ) : null}

      <Section>{t('recent')}</Section>
      {rows.length === 0 ? (
        <Empty icon="send" title={t('emptyTitle')} hint={t('emptyHint')} />
      ) : (
        <LayoutAnimationConfig skipEntering>
          {rows.map(r => (
            <FileRow key={r.id} {...r} hideName={hide} onPress={rowPress} onCancel={rowCancel} onMenu={rowMenu} />
          ))}
        </LayoutAnimationConfig>
      )}
    </Screen>
  );
}

/** "Send anything." on two lines, read once as "Send anything". It stays still. */
function Headline() {
  const c = useColors();
  return (
    <View accessible accessibilityRole="header" accessibilityLabel={t('sendSpoken')} style={styles.huge}>
      <Text style={[type.huge, {color: c.text}]}>{t('sendWord')}</Text>
      <Text numberOfLines={1} adjustsFontSizeToFit style={[type.huge, styles.descender, {color: c.text}]}>
        {t('sendAnything')}
        <Text style={{color: c.accent}}>.</Text>
      </Text>
    </View>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  huge: {marginBottom: 16},
  // The line is as tall as the font, so the g of anything needs room below it, without moving what follows.
  descender: {paddingBottom: 16, marginBottom: -16},
  actions: {gap: 12},
  ready: {flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 52, borderBottomWidth: StyleSheet.hairlineWidth},
  readyActions: {marginTop: 14},
  offline: {flexDirection: 'row', alignItems: 'center', gap: 12, marginTop: 12},
});
