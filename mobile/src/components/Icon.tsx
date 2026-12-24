// Line icons from the redesign prototype (24 x 24, 1.9 stroke, round caps), and the app mark (icons/app/svg/mark.svg).
import React from 'react';
import Svg, {Path, Rect} from 'react-native-svg';
import {radius, useColors} from '../theme';

const P = {
  send: 'M22 2 11 13M22 2l-7 20-4-9-9-4z',
  clip: 'M9 4h6v3H9zM9 5H6v16h12V5h-3',
  history: 'M12 7v5l3 2M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18',
  phone: 'M7 2h10v20H7zM11 18h2',
  pc: 'M3 4h18v12H3zM8 20h8M12 16v4',
  settings: 'M4 7h9M17 7h3M4 17h3M11 17h9M15 5v4M9 15v4',
  plus: 'M12 5v14M5 12h14',
  photo: 'M3 4h18v16H3zM3 17l5-5 4 4 3-3 6 6M15 8h1',
  video: 'M3 6h13v12H3zM16 10l5-3v10l-5-3',
  doc: 'M6 2h8l5 5v15H6zM14 2v5h5M9 13h6M9 17h6',
  audio: 'M9 18V5l11-2v13M9 18a3 3 0 1 1-3-3 3 3 0 0 1 3 3M20 16a3 3 0 1 1-3-3 3 3 0 0 1 3 3',
  folder: 'M3 6h6l2 3h10v11H3z',
  link: 'M10 14a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-1 1M14 10a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l1-1',
  check: 'M5 12l5 5 9-10',
  home: 'M4 11l8-7 8 7v9H4z',
  more: 'M12 5v.01M12 12v.01M12 19v.01',
  x: 'M6 6l12 12M18 6L6 18',
  trash: 'M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7M14 10v7',
  pin: 'M9 3h6l-1 7 4 4H6l4-4zM12 14v7',
  eye: 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6',
  warn: 'M12 7v6M12 17v.01M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18',
  chevron: 'M6 9l6 6 6-6',
  back: 'M15 5l-7 7 7 7',
} as const;

export type IconName = keyof typeof P;

export function Icon({name, size = 20, color}: {name: IconName; size?: number; color?: string}) {
  const c = useColors();
  return (
    <Svg width={size} height={size} viewBox="0 0 24 24" fill="none" accessible={false}>
      <Path d={P[name]} stroke={color ?? c.text} strokeWidth={name === 'more' ? 3 : 1.9} strokeLinecap="square" strokeLinejoin="miter" />
    </Svg>
  );
}

/** The app mark in the theme's accent. */
export function Mark({size = 30}: {size?: number}) {
  const c = useColors();
  return (
    <Svg width={size} height={size} viewBox="18 18 72 72" accessible={false}>
      <Rect x={18} y={18} width={72} height={72} rx={radius} fill={c.accent} />
      <Path d="M42 28H58L68 38V58H42ZM27 62H81L72 74H36Z" fill={c.onAccent} />
      <Path d="M34 80Q39 76 44 80T54 80T64 80T74 80" fill="none" stroke={c.onAccent} strokeWidth={3.5} strokeLinecap="square" />
    </Svg>
  );
}

/** Type icon for a file name: photo, video, audio, folder (several files or an archive) or document. */
export function kindOf(name: string, count = 1): IconName {
  if (count > 1) return 'folder';
  const ext = name.toLowerCase().split('.').pop() ?? '';
  if (['jpg', 'jpeg', 'png', 'gif', 'webp', 'heic', 'bmp', 'tif', 'tiff', 'svg'].includes(ext)) return 'photo';
  if (['mp4', 'mov', 'mkv', 'webm', 'avi', 'wmv', 'm4v', '3gp'].includes(ext)) return 'video';
  if (['mp3', 'm4a', 'wav', 'ogg', 'flac', 'aac', 'wma', 'opus'].includes(ext)) return 'audio';
  if (['zip', 'rar', '7z', 'tar', 'gz'].includes(ext)) return 'folder';
  return 'doc';
}
