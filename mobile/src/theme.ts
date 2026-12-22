// Colour tokens from docs/ui-reference.html (same values as the desktop Themes/*.xaml).
import {useColorScheme} from 'react-native';

const light = {
  bg: '#f7f8fa', surface: '#ffffff', text: '#111827', muted: '#4b5563', line: '#e5e7eb',
  primary: '#1d4ed8', onPrimary: '#ffffff', tint: '#eff4ff', ok: '#166534', bad: '#b91c1c',
};
const dark: typeof light = {
  bg: '#0f1218', surface: '#181c25', text: '#f3f4f6', muted: '#aab2bf', line: '#2c3340',
  primary: '#8ab0ff', onPrimary: '#0b1b42', tint: '#1d2842', ok: '#86efac', bad: '#fca5a5',
};

export type Colors = typeof light;
export const radius = {s: 8, card: 12, l: 16};
/** Minimum touch target (SPEC section 13). */
export const minTarget = 44;

/** Follows the system theme. The theme setting arrives with the settings screen (M7). */
export function useColors(): Colors {
  return useColorScheme() === 'dark' ? dark : light;
}
