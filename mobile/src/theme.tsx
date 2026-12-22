// Theme tokens, type and motion from docs/redesign/REDESIGN.md (sections 2, 3 and 7). Same values as the desktop app.
import React, {createContext, useCallback, useContext, useEffect, useMemo, useState} from 'react';
import {StyleSheet, useColorScheme, type TextStyle} from 'react-native';
import Animated, {Easing, useSharedValue, useAnimatedStyle, withTiming, ReduceMotion} from 'react-native-reanimated';
import {Engine} from './engine';

const light = {
  bg: '#FFFFFF', text: '#0C0C0C', muted: '#66665F', nav: '#3A3A36', line: '#E2E2DE',
  accent: '#C93F08', onAccent: '#FFFFFF', tint: '#F4F4F1', ok: '#15803D',
};
export type Colors = typeof light;
const dark: Colors = {
  bg: '#111111', text: '#F5F5F2', muted: '#A0A09A', nav: '#CFCFC9', line: '#2D2D2C',
  accent: '#FF6A33', onAccent: '#111111', tint: '#1E1E1D', ok: '#4ADE80',
};
const warm: Colors = {
  bg: '#F8F1E6', text: '#2B1D14', muted: '#6F5B4A', nav: '#4D3A2C', line: '#E0D1BB',
  accent: '#B8431A', onAccent: '#FFF8EE', tint: '#EEE2D0', ok: '#3F6212',
};

export type ThemeMode = 'system' | 'light' | 'dark' | 'warm';
export const THEMES: ThemeMode[] = ['system', 'light', 'dark', 'warm'];

/** Bundled Inter (android/app/src/main/assets/fonts). Set the family, never fontWeight, or Android fakes bold. */
export const font = {
  regular: {fontFamily: 'Inter_400Regular'},
  medium: {fontFamily: 'Inter_500Medium'},
  semi: {fontFamily: 'Inter_600SemiBold'},
  bold: {fontFamily: 'Inter_700Bold'},
  heavy: {fontFamily: 'Inter_800ExtraBold'},
} satisfies Record<string, TextStyle>;

/** Type scale (REDESIGN section 3, phone sizes). */
export const type = {
  huge: {...font.heavy, fontSize: 58, lineHeight: 58, letterSpacing: -58 * 0.045},
  title: {...font.heavy, fontSize: 30, letterSpacing: -0.8},
  rowTitle: {...font.semi, fontSize: 14},
  body: {...font.regular, fontSize: 14},
  small: {...font.regular, fontSize: 12.5},
  section: {...font.bold, fontSize: 13},
} satisfies Record<string, TextStyle>;

/** Minimum touch target (REDESIGN section 9). */
export const minTarget = 44;
/** The one corner radius for every shape (REDESIGN section 3): square everywhere. */
export const radius = 0;

/** "Out" easing, cubic-bezier(0.2, 0.8, 0.2, 1). */
export const out = Easing.bezier(0.2, 0.8, 0.2, 1);
/** withTiming options; Reanimated skips to the end when the phone's Remove animations is on. */
export const timing = (ms: number) => ({duration: ms, easing: out, reduceMotion: ReduceMotion.System});

type Theme = {c: Colors; mode: ThemeMode; dark: boolean; setMode: (m: ThemeMode) => void};
const ThemeContext = createContext<Theme>({c: light, mode: 'system', dark: false, setMode: () => {}});

/** System follows the phone and never picks Warm. A change fades over 350 ms (REDESIGN section 2). */
export function ThemeProvider({children}: {children: React.ReactNode}) {
  const scheme = useColorScheme();
  const [mode, setModeState] = useState<ThemeMode>(() => (THEMES as string[]).includes(Engine.getSetting('theme')) ? (Engine.getSetting('theme') as ThemeMode) : 'system');
  const [fadeFrom, setFadeFrom] = useState<string | null>(null);
  const fade = useSharedValue(0);
  const effective = mode === 'system' ? (scheme === 'dark' ? 'dark' : 'light') : mode;
  const c = effective === 'dark' ? dark : effective === 'warm' ? warm : light;

  useEffect(() => Engine.setBarsDark(effective === 'dark'), [effective]);

  const setMode = useCallback((m: ThemeMode) => {
    Engine.setSetting('theme', m);
    setFadeFrom(c.bg);
    fade.value = 1;
    fade.value = withTiming(0, {...timing(350), easing: Easing.linear});
    setModeState(m);
  }, [c.bg, fade]);

  const veil = useAnimatedStyle(() => ({opacity: fade.value}));
  const value = useMemo(() => ({c, mode, dark: effective === 'dark', setMode}), [c, mode, effective, setMode]);
  return (
    <ThemeContext.Provider value={value}>
      {children}
      {/* The old background fades away over the new colours. */}
      {fadeFrom ? <Animated.View pointerEvents="none" style={[StyleSheet.absoluteFill, {backgroundColor: fadeFrom}, veil]} /> : null}
    </ThemeContext.Provider>
  );
}

export const useTheme = () => useContext(ThemeContext);
export const useColors = () => useContext(ThemeContext).c;

/** For tests and non-React code. */
export const palettes = {light, dark, warm};
