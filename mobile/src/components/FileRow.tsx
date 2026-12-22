// File row (REDESIGN section 5): type icon, name, status, then %, tick or warning; a 4 px bar and cancel while running.
import React, {memo, useEffect, useRef} from 'react';
import {Pressable, StyleSheet, Text, View} from 'react-native';
import Animated, {Easing, FadeInUp, useAnimatedProps, useAnimatedStyle, useSharedValue, withSequence, withTiming} from 'react-native-reanimated';
import Svg, {Path} from 'react-native-svg';
import type {RowState} from '../format';
import {t} from '../strings';
import {font, out, radius, timing, type, useColors} from '../theme';
import {Icon, kindOf} from './Icon';
import {IconButton} from './ui';

const AnimatedPath = Animated.createAnimatedComponent(Path);

type Props = {
  id: string;
  name: string;
  count: number;
  state: RowState;
  status: string;
  pct: number;
  hideName: boolean;
  /** New rows slide in (450 ms). Off in long scrolling lists, where rows mount as they scroll into view. */
  slide?: boolean;
  /** Open a received file, or retry a failed send. */
  onPress?: (id: string) => void;
  onCancel?: (id: string) => void;
  onMenu?: (id: string) => void;
};

/** Memoised: a progress event re-renders only the row it changed. */
export const FileRow = memo(function Row(p: Props) {
  const c = useColors();
  const was = useRef(p.state);
  const justDone = was.current === 'running' && p.state === 'done';
  was.current = p.state;
  const name = p.hideName ? t('hiddenName') : p.name;
  return (
    <Animated.View entering={p.slide === false ? undefined : FadeInUp.duration(450).easing(out)} style={[styles.row, {borderBottomColor: c.line}]}>
      <View style={styles.line}>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${name}, ${p.status}`}
          disabled={!p.onPress}
          onPress={() => p.onPress?.(p.id)}
          style={({pressed}) => [styles.go, pressed && {backgroundColor: c.tint}]}>
          <Icon name={kindOf(p.name, p.count)} size={22} color={c.text} />
          <View style={styles.text}>
            <Text numberOfLines={1} style={[type.rowTitle, {color: c.text}, p.hideName && {color: c.muted}]}>{name}</Text>
            <Text numberOfLines={1} style={[type.small, {color: c.muted}]}>{p.status}</Text>
          </View>
          {p.state === 'running' ? (
            <Text style={[font.bold, styles.pct, {color: c.accent}]}>{p.pct}%</Text>
          ) : p.state === 'done' ? (
            <Tick draw={justDone} />
          ) : (
            <Icon name="warn" color={c.accent} />
          )}
        </Pressable>
        {p.state === 'running' && p.onCancel ? (
          <IconButton name="x" label={t('cancelTransfer')} onPress={() => p.onCancel!(p.id)} />
        ) : p.onMenu ? (
          <IconButton name="more" label={t('moreOptions')} onPress={() => p.onMenu!(p.id)} />
        ) : null}
      </View>
      {p.state === 'running' ? <Bar pct={p.pct} /> : null}
    </Animated.View>
  );
});

/** The bar eases between progress events on the UI thread. */
function Bar({pct}: {pct: number}) {
  const c = useColors();
  const w = useSharedValue(pct);
  useEffect(() => { w.value = withTiming(pct, {duration: 120, easing: Easing.linear}); }, [pct, w]);
  const style = useAnimatedStyle(() => ({width: `${w.value}%`}));
  return (
    <View style={[styles.track, {backgroundColor: c.line}]} accessibilityRole="progressbar" accessibilityValue={{min: 0, max: 100, now: pct}}>
      <Animated.View style={[styles.fill, {backgroundColor: c.accent}, style]} />
    </View>
  );
}

/** Tick in the accent; it pops and draws itself (450 ms) when the transfer finishes on screen. */
function Tick({draw}: {draw: boolean}) {
  const c = useColors();
  const dash = useSharedValue(draw ? 24 : 0);
  const scale = useSharedValue(draw ? 0.6 : 1);
  useEffect(() => {
    if (!draw) return;
    dash.value = withTiming(0, timing(450));
    scale.value = withSequence(withTiming(1.12, timing(240)), withTiming(1, timing(160)));
  }, [draw, dash, scale]);
  const props = useAnimatedProps(() => ({strokeDashoffset: dash.value}));
  const pop = useAnimatedStyle(() => ({transform: [{scale: scale.value}]}));
  return (
    <Animated.View style={pop}>
      <Svg width={20} height={20} viewBox="0 0 24 24" fill="none">
        <AnimatedPath d="M5 12l5 5 9-10" stroke={c.accent} strokeWidth={1.9} strokeLinecap="square" strokeLinejoin="miter" strokeDasharray={24} animatedProps={props} />
      </Svg>
    </Animated.View>
  );
}

const styles = StyleSheet.create({
  row: {borderBottomWidth: 1},
  line: {flexDirection: 'row', alignItems: 'center', gap: 4},
  go: {flex: 1, minWidth: 0, flexDirection: 'row', alignItems: 'center', gap: 14, minHeight: 62, paddingVertical: 8, paddingHorizontal: 4, borderRadius: radius},
  text: {flex: 1, minWidth: 0},
  pct: {fontSize: 14, fontVariant: ['tabular-nums']},
  track: {height: 4, marginTop: -2, overflow: 'hidden'},
  fill: {height: 4},
});
