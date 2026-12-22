// Home: "Send anything." headline, the PC chip, Choose files / Send clipboard, then Recent (4 rows).
import React, {useCallback, useEffect, useRef, useState} from 'react';
import {AppState, Linking, StyleSheet, Text, View} from 'react-native';
import {useIsFocused} from '@react-navigation/native';
import Animated, {LayoutAnimationConfig, runOnJS, useAnimatedStyle, useReducedMotion, useSharedValue, withTiming} from 'react-native-reanimated';
import {FileRow} from '../components/FileRow';
import {kindOf} from '../components/Icon';
import {setFlyTarget, ui} from '../components/Overlay';
import {Button, Chip, Empty, Screen, Section, Txt} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {recentRows, rowCancel, rowMenu, rowPress, useHistory} from '../history';
import {useSwitch} from '../prefs';
import {errorText, t, type StringKey} from '../strings';
import {timing, type, useColors} from '../theme';

export function HomeScreen() {
  const s = useEngine();
  const {list, hidden} = useHistory();
  const [hide] = useSwitch('hideNames');
  const connected = s.status === 'connected';
  const pc = s.pcs.find(p => p.status === 'connected')?.name ?? s.pcs[0]?.name ?? '';
  const problem = errorText(s.error);
  const rows = recentRows(s.transfers, list, hidden, 4);

  // Sent files fly to the chip.
  const chip = useRef<React.ComponentRef<typeof View>>(null);
  const measure = useCallback(() => chip.current?.measureInWindow((x, y, w, h) => setFlyTarget({x: x + 28, y: y + h / 2})), []);
  useEffect(() => () => setFlyTarget(null), []);

  const pick = async () => {
    try {
      const n = await Engine.pickAndSend('any');
      const sent = Engine.getState().transfers.find(x => !x.incoming);
      if (n > 0) ui.fly(sent ? kindOf(sent.name, sent.fileCount) : 'doc', 'out');
    } catch (e: any) {
      const text = errorText(e?.code ?? 'FAILED', 'err_FAILED');
      if (text) ui.toast(text);
    }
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
      {!connected && s.status !== 'connecting' ? (
        <View style={styles.offline} accessibilityLiveRegion="polite">
          <Txt muted style={styles.flex}>{problem ?? t('pcOffline')}</Txt>
          {s.error === 'LOCAL_NETWORK_DENIED' ? (
            <Button kind="small" title={t('openSettings')} onPress={() => Linking.openSettings()} />
          ) : (
            <Button kind="small" title={t('tryAgain')} onPress={() => Engine.reconnect()} />
          )}
        </View>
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

/** "Send" and a word that changes every 2.6 s: out 250 ms, in 450 ms. Read once as "Send anything". */
function Headline() {
  const c = useColors();
  const words = t('sendWords').split('|');
  const [i, setI] = useState(0);
  const y = useSharedValue(0);
  const focused = useIsFocused();
  const still = useReducedMotion();
  const [front, setFront] = useState(AppState.currentState === 'active');
  useEffect(() => {
    const sub = AppState.addEventListener('change', st => setFront(st === 'active'));
    return () => sub.remove();
  }, []);

  useEffect(() => {
    if (!focused || !front || still) return;
    const next = () => setI(n => (n + 1) % words.length);
    const leave = timing(250);
    const enter = timing(450); // built here: the callback below runs on the UI thread
    const id = setInterval(() => {
      y.value = withTiming(-1, leave, done => {
        if (!done) return;
        runOnJS(next)();
        y.value = 0.6;
        y.value = withTiming(0, enter);
      });
    }, 2600);
    return () => clearInterval(id);
  }, [focused, front, still, words.length, y]);

  const word = useAnimatedStyle(() => ({opacity: 1 - Math.abs(y.value), transform: [{translateY: y.value * 0.7 * 58}]}));
  return (
    <View accessible accessibilityRole="header" accessibilityLabel={t('sendSpoken')} style={styles.huge}>
      <Text style={[type.huge, {color: c.text}]}>{t('sendWord')}</Text>
      <View style={styles.clip}>
        <Animated.Text numberOfLines={1} adjustsFontSizeToFit style={[type.huge, {color: c.text}, word]}>
          {words[i]}
          <Text style={{color: c.accent}}>.</Text>
        </Animated.Text>
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  huge: {marginBottom: 16},
  clip: {overflow: 'hidden', paddingBottom: 10, marginBottom: -10},
  actions: {gap: 12},
  offline: {flexDirection: 'row', alignItems: 'center', gap: 12, marginTop: 12},
});
