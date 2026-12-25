// Building blocks from docs/redesign (sections 3 to 5): no boxes, 1 px dividers, 4 px corners, 50 high buttons.
import React, {useCallback, useEffect} from 'react';
import {AppState, Pressable, ScrollView, StyleSheet, Text, TextInput, View, type TextInputProps, type TextStyle, type ViewStyle} from 'react-native';
import {useFocusEffect, useIsFocused, useNavigation} from '@react-navigation/native';
import {SafeAreaView} from 'react-native-safe-area-context';
import Animated, {
  cancelAnimation, Easing, useAnimatedStyle, useSharedValue, withRepeat, withSequence, withTiming,
} from 'react-native-reanimated';
import {activePc, Engine, useEngine} from '../engine';
import type {PcState} from '../native/NativeCopyFerryEngine';
import {ui} from './Overlay';
import {t} from '../strings';
import {font, minTarget, radius, timing, type, useColors} from '../theme';
import {Icon, type IconName} from './Icon';

/** A tab or stack screen: 20 padding, and the content rises in when the screen is shown (REDESIGN section 7). */
export function Screen(props: {children: React.ReactNode; scroll?: boolean; top?: boolean}) {
  const c = useColors();
  const rise = useSharedValue(0);
  useFocusEffect(useCallback(() => {
    rise.value = 22;
    rise.value = withTiming(0, timing(350));
  }, [rise]));
  const style = useAnimatedStyle(() => ({transform: [{translateY: rise.value}], opacity: 1 - rise.value / 22}));
  const body = <Animated.View style={[styles.content, style]}>{props.children}</Animated.View>;
  return (
    <SafeAreaView edges={props.top === false ? ['left', 'right'] : ['top', 'left', 'right']} style={[styles.flex, {backgroundColor: c.bg}]}>
      {props.scroll === false ? <View style={[styles.flex, styles.pad, styles.noBottom]}>{body}</View> : (
        <ScrollView contentContainerStyle={styles.pad} keyboardShouldPersistTaps="handled">{body}</ScrollView>
      )}
    </SafeAreaView>
  );
}

/** Page title; stack screens (Devices, Pair) get a Back button before it. */
export function Title({children, back}: {children: string; back?: () => void}) {
  const c = useColors();
  const title = <Text accessibilityRole="header" style={[type.title, styles.title, {color: c.text}]}>{children}</Text>;
  if (!back) return title;
  return (
    <View style={styles.backRow}>
      <IconButton name="back" label={t('back')} onPress={back} />
      {title}
    </View>
  );
}

export function Section({children}: {children: string}) {
  const c = useColors();
  return <Text accessibilityRole="header" style={[type.section, styles.section, {color: c.muted}]}>{children}</Text>;
}

export function Txt(props: {children: React.ReactNode; muted?: boolean; small?: boolean; style?: TextStyle; lines?: number; center?: boolean}) {
  const c = useColors();
  return (
    <Text numberOfLines={props.lines} style={[props.small ? type.small : type.body, {color: props.muted ? c.muted : c.text}, props.center && styles.center, props.style]}>
      {props.children}
    </Text>
  );
}

/** Hover is touch here: press shrinks to 97% (150 ms). */
function usePress() {
  const scale = useSharedValue(1);
  const style = useAnimatedStyle(() => ({transform: [{scale: scale.value}]}));
  return {
    style,
    onPressIn: () => { scale.value = withTiming(0.97, timing(150)); },
    onPressOut: () => { scale.value = withTiming(1, timing(150)); },
  };
}

export function Button(props: {
  title: string;
  onPress?: () => void;
  kind?: 'fill' | 'outline' | 'small';
  icon?: IconName;
  disabled?: boolean;
  wide?: boolean;
  hint?: string;
  style?: ViewStyle;
}) {
  const c = useColors();
  const press = usePress();
  const kind = props.kind ?? 'outline';
  const fill = kind === 'fill';
  const fg = fill ? c.bg : c.text;
  return (
    <Animated.View style={[press.style, props.wide && styles.wide, props.style]}>
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={props.title}
        accessibilityHint={props.hint}
        accessibilityState={{disabled: !!props.disabled}}
        disabled={props.disabled}
        onPress={props.onPress}
        onPressIn={press.onPressIn}
        onPressOut={press.onPressOut}
        style={[
          kind === 'small' ? styles.small : styles.button,
          {
            backgroundColor: fill ? c.text : 'transparent',
            borderColor: kind === 'small' ? c.line : c.text,
            opacity: props.disabled ? 0.4 : 1,
          },
        ]}>
        {props.icon ? <Icon name={props.icon} color={fg} /> : null}
        <Text style={[kind === 'small' ? font.semi : font.bold, styles.buttonText, {color: fg}]}>{props.title}</Text>
      </Pressable>
    </Animated.View>
  );
}

/** 44 x 44 icon button with a spoken label. [active] shows the accent (pin, hide names). */
export function IconButton(props: {name: IconName; label: string; onPress: () => void; active?: boolean; disabled?: boolean}) {
  const c = useColors();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={props.label}
      accessibilityState={props.active === undefined ? {disabled: !!props.disabled} : {selected: props.active, disabled: !!props.disabled}}
      onPress={props.onPress}
      disabled={props.disabled}
      hitSlop={4}
      style={({pressed}) => [styles.iconButton, pressed && {backgroundColor: c.tint}, props.disabled && {opacity: 0.4}]}>
      <Icon name={props.name} color={props.active ? c.accent : c.muted} />
    </Pressable>
  );
}

/** 50 x 30 switch; the knob slides in 220 ms. */
export function Switch(props: {value: boolean; onChange: (v: boolean) => void; label: string}) {
  const c = useColors();
  const x = useSharedValue(props.value ? 20 : 0);
  useEffect(() => { x.value = withTiming(props.value ? 20 : 0, timing(220)); }, [props.value, x]);
  const knob = useAnimatedStyle(() => ({transform: [{translateX: x.value}]}));
  return (
    <Pressable
      accessibilityRole="switch"
      accessibilityLabel={props.label}
      accessibilityState={{checked: props.value}}
      onPress={() => props.onChange(!props.value)}
      hitSlop={7}
      style={[styles.track, {borderColor: props.value ? c.accent : c.muted, backgroundColor: props.value ? c.accent : 'transparent'}]}>
      <Animated.View style={[styles.knob, {backgroundColor: props.value ? c.onAccent : c.muted}, knob]} />
    </Pressable>
  );
}

/** Segmented choice (theme, accept files). */
export function Seg<T extends string>(props: {options: {id: T; label: string}[]; value: T; onChange: (v: T) => void; label: string}) {
  const c = useColors();
  return (
    <View accessibilityRole="radiogroup" accessibilityLabel={props.label} style={[styles.seg, {borderColor: c.muted}]}>
      {props.options.map(o => {
        const on = o.id === props.value;
        return (
          <Pressable
            key={o.id}
            accessibilityRole="radio"
            accessibilityState={{checked: on}}
            accessibilityLabel={o.label}
            onPress={() => props.onChange(o.id)}
            style={[styles.segItem, on && {backgroundColor: c.text}]}>
            <Text style={[font.semi, styles.segText, {color: on ? c.bg : c.text}]}>{o.label}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

export function Field(props: TextInputProps & {label: string}) {
  const c = useColors();
  const [focus, setFocus] = React.useState(false);
  return (
    <TextInput
      placeholderTextColor={c.muted}
      accessibilityLabel={props.label}
      {...props}
      onFocus={e => { setFocus(true); props.onFocus?.(e); }}
      onBlur={e => { setFocus(false); props.onBlur?.(e); }}
      style={[type.body, styles.field, {color: c.text, borderColor: focus ? c.accent : c.muted, borderWidth: focus ? 2 : 1, paddingHorizontal: focus ? 13 : 14}, props.style]}
    />
  );
}

/** A settings row: label and help on the left, the control on the right. */
export function SetRow(props: {title: string; hint?: string; right?: React.ReactNode; wide?: boolean}) {
  const c = useColors();
  return (
    <View style={[styles.set, {borderBottomColor: c.line}, props.wide && styles.wrap]}>
      <View style={styles.flexShrink}>
        <Text style={[font.semi, styles.setTitle, {color: c.text}]}>{props.title}</Text>
        {props.hint ? <Txt small muted>{props.hint}</Txt> : null}
      </View>
      {props.right}
    </View>
  );
}

/** Empty state: icon, a short bold line, one line of help. */
export function Empty(props: {icon: IconName; title: string; hint: string}) {
  const c = useColors();
  return (
    <View style={styles.empty} accessible accessibilityLabel={`${props.title}. ${props.hint}`}>
      <Icon name={props.icon} size={40} color={c.muted} />
      <Text style={[font.bold, styles.emptyTitle, {color: c.text}]}>{props.title}</Text>
      <Txt muted center>{props.hint}</Txt>
    </View>
  );
}

/** The active PC and its state. Opens Devices, or with 2 or more PCs the Send to sheet. Grey with a still dot when offline. */
export function Chip({onPress}: {onPress?: () => void}) {
  const c = useColors();
  const s = useEngine();
  const nav = useNavigation<{navigate: (r: 'Devices') => void}>();
  const pc = activePc(s);
  const on = pc?.status === 'connected';
  const stateOf = (p: PcState) => (p.status === 'connected' ? t('connected') : p.status === 'connecting' ? t('connecting') : t('offlineShort'));
  // Files moving (or waiting their turn): the active PC stays put until they finish.
  const busy = s.transfers.some(x => x.state === 'waiting' || x.state === 'transferring');
  const state = !pc ? '' : busy ? t('transferring') : stateOf(pc);
  // With 2 or more paired PCs, the chip picks the one sends go to, and says so.
  const many = s.pcs.length > 1;
  const open = () => {
    if (s.pcs.length <= 1) return nav.navigate('Devices');
    if (busy) return ui.toast(t('switchBusy'));
    ui.menu(t('sendTo'), [
      ...s.pcs.map(p => ({
        label: `${p.name} · ${stateOf(p)}${p.id === pc?.id ? ` · ${t('inUse')}` : ''}`,
        onPress: () => Engine.setSetting('activePc', p.id),
      })),
      {label: t('manageDevices'), onPress: () => nav.navigate('Devices')},
    ]);
  };
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${pc?.name ?? ''}, ${state}`}
      accessibilityHint={many && !busy ? t('switchPcHint') : undefined}
      onPress={onPress ?? open}
      style={({pressed}) => [styles.chip, {borderColor: pressed ? c.muted : c.line}]}>
      <View style={[styles.chipIcon, {backgroundColor: c.tint}]}><Icon name="pc" color={c.accent} /></View>
      <View style={styles.flexShrink}>
        <Text numberOfLines={1} style={[font.semi, {color: c.text}]}>{pc?.name}</Text>
        <View style={styles.rowCenter}>
          <Dot on={on} />
          <Text numberOfLines={1} style={[type.small, styles.flexShrink, {color: c.muted}]}>{many && !busy ? `${state} · ${t('tapToSwitch')}` : state}</Text>
        </View>
      </View>
      {many && !busy ? <Icon name="chevron" color={c.muted} /> : null}
    </Pressable>
  );
}

/** Connected dot with a ping ring every 2.2 s, only while the screen is shown and the app is in front. */
function Dot({on}: {on: boolean}) {
  const c = useColors();
  const focused = useIsFocused();
  const [active, setActive] = React.useState(AppState.currentState === 'active');
  useEffect(() => {
    const sub = AppState.addEventListener('change', s => setActive(s === 'active'));
    return () => sub.remove();
  }, []);
  const ring = useSharedValue(0);
  const run = on && focused && active;
  useEffect(() => {
    if (run) ring.value = withRepeat(withSequence(withTiming(0, {duration: 0}), withTiming(1, {duration: 1540, easing: Easing.out(Easing.quad)}), withTiming(1, {duration: 660})), -1);
    else { cancelAnimation(ring); ring.value = 0; }
  }, [run, ring]);
  const ringStyle = useAnimatedStyle(() => ({opacity: ring.value === 0 ? 0 : 0.6 * (1 - ring.value), transform: [{scale: 1 + ring.value * 2}]}));
  return (
    <View style={styles.dotBox}>
      <Animated.View style={[styles.dot, {backgroundColor: c.ok}, ringStyle]} />
      <View style={[styles.dot, styles.abs, {backgroundColor: on ? c.ok : c.muted}]} />
    </View>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  flexShrink: {flex: 1, minWidth: 0},
  pad: {padding: 20, paddingBottom: 110, flexGrow: 1},
  content: {flexGrow: 1},
  noBottom: {paddingBottom: 0},
  title: {marginBottom: 16},
  backRow: {flexDirection: 'row', alignItems: 'flex-start', gap: 4, marginLeft: -10},
  section: {marginTop: 26, marginBottom: 4},
  center: {textAlign: 'center'},
  wide: {alignSelf: 'stretch'},
  wrap: {flexWrap: 'wrap'},
  rowCenter: {flexDirection: 'row', alignItems: 'center'},
  button: {minHeight: 50, borderRadius: radius, borderWidth: 1.5, paddingHorizontal: 22, flexDirection: 'row', gap: 10, alignItems: 'center', justifyContent: 'center'},
  small: {minHeight: minTarget, borderRadius: radius, borderWidth: 1, paddingHorizontal: 14, flexDirection: 'row', gap: 8, alignItems: 'center', justifyContent: 'center'},
  buttonText: {fontSize: 14},
  iconButton: {width: minTarget, height: minTarget, borderRadius: radius, alignItems: 'center', justifyContent: 'center'},
  track: {width: 50, height: 30, borderRadius: radius, borderWidth: 1.5, padding: 3, justifyContent: 'center'},
  knob: {width: 21, height: 21, borderRadius: radius},
  seg: {flexDirection: 'row', flexWrap: 'wrap', borderWidth: 1, borderRadius: radius, padding: 1},
  segItem: {minHeight: 40, paddingHorizontal: 12, borderRadius: radius, justifyContent: 'center'},
  segText: {fontSize: 14},
  field: {minHeight: 48, borderRadius: radius, flexGrow: 1, flexShrink: 1},
  set: {flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 14, minHeight: 62, paddingVertical: 9, borderBottomWidth: 1},
  setTitle: {fontSize: 14},
  empty: {alignItems: 'center', paddingVertical: 48, paddingHorizontal: 10, gap: 4},
  emptyTitle: {fontSize: 17, marginTop: 8},
  chip: {flexDirection: 'row', gap: 11, alignItems: 'center', borderWidth: 1, borderRadius: radius, padding: 10, minHeight: 56, marginBottom: 16},
  chipIcon: {width: 36, height: 36, borderRadius: radius, alignItems: 'center', justifyContent: 'center'},
  dotBox: {width: 8, height: 8, marginRight: 6},
  dot: {width: 8, height: 8, borderRadius: radius},
  abs: {position: 'absolute'},
});
