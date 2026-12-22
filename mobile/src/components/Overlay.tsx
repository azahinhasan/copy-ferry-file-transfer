// Messages, bottom sheets and the send/receive animation (REDESIGN sections 5 and 7), shown above every screen.
import React, {useCallback, useEffect, useImperativeHandle, useRef, useState} from 'react';
import {AccessibilityInfo, Dimensions, Modal, Pressable, StyleSheet, Text, View} from 'react-native';
import Animated, {FadeIn, FadeInDown, FadeOut, ReduceMotion, SlideInDown, SlideOutDown, useAnimatedStyle, useSharedValue, withTiming, runOnJS} from 'react-native-reanimated';
import {useSafeAreaInsets} from 'react-native-safe-area-context';
import {font, minTarget, out, radius, timing, useColors} from '../theme';
import {Button} from './ui';
import {Icon, type IconName} from './Icon';
import {t} from '../strings';

type ToastItem = {id: number; text: string; action?: string; onAction?: () => void; onExpired?: () => void; done?: boolean};
type SheetSpec = {title: string; body?: string; ok: string; cancel: string; resolve: (ok: boolean) => void};

type Api = {
  toast: (text: string, opts?: {action?: string; onAction?: () => void; onExpired?: () => void}) => void;
  confirm: (title: string, body: string | undefined, ok: string, cancel: string) => Promise<boolean>;
  fly: (kind: IconName, dir: 'out' | 'in') => void;
  /** A row's More options: a sheet listing the actions. */
  menu: (title: string, items: {label: string; onPress: () => void}[]) => void;
};

const host = React.createRef<Api>();
/** Where sent files fly to: the device chip, measured on screen. */
let flyTarget: {x: number; y: number} | null = null;

export const ui: Api = {
  toast: (text, opts) => (host.current ? host.current.toast(text, opts) : opts?.onExpired?.()),
  confirm: (title, body, ok, cancel) => host.current?.confirm(title, body, ok, cancel) ?? Promise.resolve(false),
  fly: (kind, dir) => host.current?.fly(kind, dir),
  menu: (title, items) => host.current?.menu(title, items),
};

export function setFlyTarget(p: {x: number; y: number} | null) {
  flyTarget = p;
}

const ENTER = ReduceMotion.System;

/** Put once at the root. Toasts sit above the tab bar. */
export function OverlayHost() {
  const c = useColors();
  const insets = useSafeAreaInsets();
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const [sheet, setSheet] = useState<SheetSpec | null>(null);
  const [menu, setMenu] = useState<{title: string; items: {label: string; onPress: () => void}[]} | null>(null);
  const [flights, setFlights] = useState<{id: number; kind: IconName; dir: 'out' | 'in'}[]>([]);
  const next = useRef(1);

  const close = useCallback((id: number, expired: boolean) => {
    setToasts(list => {
      const item = list.find(x => x.id === id);
      if (item && !item.done) {
        item.done = true;
        if (expired) setTimeout(() => item.onExpired?.(), 0);
      }
      return list.filter(x => x.id !== id);
    });
  }, []);

  useImperativeHandle(host, () => ({
    toast: (text, opts) => {
      const id = next.current++;
      setToasts(list => {
        // At most two: the oldest leaves at once and counts as expired.
        const keep = [...list];
        while (keep.length >= 2) {
          const old = keep.shift()!;
          if (!old.done) { old.done = true; setTimeout(() => old.onExpired?.(), 0); }
        }
        return [...keep, {id, text, ...opts}];
      });
      AccessibilityInfo.announceForAccessibility(text);
      setTimeout(() => close(id, true), 4200);
    },
    confirm: (title, body, ok, cancel) => new Promise<boolean>(resolve => setSheet({title, body, ok, cancel, resolve})),
    fly: (kind, dir) => setFlights(f => [...f, {id: next.current++, kind, dir}]),
    menu: (title, items) => setMenu({title, items}),
  }), [close]);

  const answer = (ok: boolean) => {
    sheet?.resolve(ok);
    setSheet(null);
  };

  return (
    <>
      <View pointerEvents="box-none" style={[styles.toasts, {bottom: 88 + insets.bottom}]}>
        {toasts.map(x => (
          <Animated.View key={x.id} entering={FadeInDown.duration(300).easing(out).reduceMotion(ENTER)} exiting={FadeOut.duration(200).reduceMotion(ENTER)}
            style={[styles.toast, {backgroundColor: c.text}]} accessibilityLiveRegion="polite">
            <Text style={[font.semi, styles.toastText, {color: c.bg}]}>{x.text}</Text>
            {x.action ? (
              <Pressable accessibilityRole="button" onPress={() => { close(x.id, false); x.onAction?.(); }} style={styles.toastButton}>
                <Text style={[font.heavy, styles.underline, {color: c.bg}]}>{x.action}</Text>
              </Pressable>
            ) : null}
          </Animated.View>
        ))}
      </View>

      {flights.map(f => <Flight key={f.id} kind={f.kind} dir={f.dir} done={() => setFlights(l => l.filter(x => x.id !== f.id))} />)}

      <Sheet spec={sheet} onAnswer={answer} />
      <Sheet spec={menu && {title: menu.title, ok: '', cancel: t('close')}} onAnswer={() => setMenu(null)}>
        {menu?.items.map(item => (
          <Pressable key={item.label} accessibilityRole="button" onPress={() => { setMenu(null); item.onPress(); }}
            style={({pressed}) => [styles.menuItem, {borderBottomColor: c.line}, pressed && {backgroundColor: c.tint}]}>
            <Text style={[font.semi, styles.menuText, {color: c.text}]}>{item.label}</Text>
          </Pressable>
        ))}
      </Sheet>
    </>
  );
}

/** Bottom sheet with a main action and a way out. Tapping outside or Back counts as the way out. */
export function Sheet({spec, onAnswer, children}: {spec: Omit<SheetSpec, 'resolve'> | null; onAnswer: (ok: boolean) => void; children?: React.ReactNode}) {
  const c = useColors();
  const insets = useSafeAreaInsets();
  return (
    <Modal visible={!!spec} transparent animationType="none" statusBarTranslucent navigationBarTranslucent onRequestClose={() => onAnswer(false)}>
      {spec ? (
        <Animated.View entering={FadeIn.duration(200).reduceMotion(ENTER)} style={styles.scrim}>
          <Pressable style={StyleSheet.absoluteFill} onPress={() => onAnswer(false)} accessibilityLabel={spec.cancel} />
          <Animated.View entering={SlideInDown.duration(300).easing(out).reduceMotion(ENTER)} exiting={SlideOutDown.duration(200).reduceMotion(ENTER)}
            accessibilityViewIsModal style={[styles.sheet, {backgroundColor: c.bg, paddingBottom: 28 + insets.bottom}]}>
            <Text accessibilityRole="header" style={[font.heavy, styles.sheetTitle, {color: c.text}]}>{spec.title}</Text>
            {spec.body ? <Text style={[font.regular, styles.sheetBody, {color: c.muted}]}>{spec.body}</Text> : null}
            {children}
            <View style={styles.sheetActions}>
              {spec.ok ? <Button kind="fill" title={spec.ok} onPress={() => onAnswer(true)} wide /> : null}
              <Button kind="small" title={spec.cancel} onPress={() => onAnswer(false)} />
            </View>
          </Animated.View>
        </Animated.View>
      ) : null}
    </Modal>
  );
}

/** An accent square: to the chip when sending (750 ms), or down from the top when something arrives (450 ms). */
function Flight({kind, dir, done}: {kind: IconName; dir: 'out' | 'in'; done: () => void}) {
  const c = useColors();
  const {width, height} = Dimensions.get('window');
  const from = dir === 'out' ? {x: width / 2 - 26, y: height * 0.45} : {x: width / 2 - 26, y: -60};
  const to = dir === 'out' ? (flyTarget ? {x: flyTarget.x - 26, y: flyTarget.y - 26} : {x: 20, y: 120}) : {x: width / 2 - 26, y: height * 0.3};
  const p = useSharedValue(0);
  const finish = useRef(done);
  finish.current = done;
  useEffect(() => {
    const end = () => finish.current();
    p.value = withTiming(1, timing(dir === 'out' ? 750 : 450), () => runOnJS(end)());
  }, [p, dir]);
  const style = useAnimatedStyle(() => {
    const v = p.value;
    const arc = dir === 'out' ? -80 * Math.sin(Math.PI * v) : 0;
    return {
      opacity: v < 0.7 ? 1 : (1 - v) / 0.3,
      transform: [
        {translateX: from.x + (to.x - from.x) * v},
        {translateY: from.y + (to.y - from.y) * v + arc},
        {scale: dir === 'out' ? 1 - 0.6 * v : 1},
      ],
    };
  });
  return (
    <Animated.View pointerEvents="none" style={[styles.fly, {backgroundColor: c.accent}, style]}>
      <Icon name={kind} size={26} color={c.onAccent} />
    </Animated.View>
  );
}

const styles = StyleSheet.create({
  toasts: {position: 'absolute', left: 14, right: 14, alignItems: 'center', gap: 8},
  toast: {flexDirection: 'row', alignItems: 'center', borderRadius: radius.control, paddingLeft: 16, paddingRight: 6, minHeight: minTarget, maxWidth: '100%'},
  toastText: {paddingVertical: 10, paddingRight: 10, flexShrink: 1, fontSize: 14},
  toastButton: {minHeight: 38, minWidth: minTarget, paddingHorizontal: 10, justifyContent: 'center'},
  underline: {textDecorationLine: 'underline', fontSize: 14},
  scrim: {flex: 1, backgroundColor: '#0007', justifyContent: 'flex-end'},
  sheet: {borderTopLeftRadius: radius.sheet, borderTopRightRadius: radius.sheet, padding: 24},
  sheetTitle: {fontSize: 22, letterSpacing: -0.4, marginBottom: 6},
  sheetBody: {fontSize: 14, lineHeight: 20},
  sheetActions: {marginTop: 18, gap: 12},
  menuItem: {minHeight: 52, justifyContent: 'center', borderBottomWidth: 1, paddingHorizontal: 4},
  menuText: {fontSize: 15},
  fly: {position: 'absolute', left: 0, top: 0, width: 52, height: 52, borderRadius: 6, alignItems: 'center', justifyContent: 'center'},
});
