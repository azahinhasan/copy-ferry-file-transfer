// Building blocks matching docs/ui-reference.html: buttons, cards, rows.
import React, {useContext} from 'react';
import {Pressable, ScrollView, StyleSheet, Text, View, type ViewStyle} from 'react-native';
import {HeaderShownContext} from '@react-navigation/elements';
import {SafeAreaView} from 'react-native-safe-area-context';
import {minTarget, radius, useColors} from '../theme';

type ButtonKind = 'normal' | 'primary' | 'hero';

export function Button(props: {
  title: string;
  onPress?: () => void;
  kind?: ButtonKind;
  disabled?: boolean;
  wide?: boolean;
  hint?: string;
  /** For a choice among several (filters): read out as selected. */
  selected?: boolean;
}) {
  const c = useColors();
  const kind = props.kind ?? 'normal';
  const filled = kind !== 'normal';
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={props.title}
      accessibilityHint={props.hint}
      accessibilityState={{disabled: !!props.disabled, selected: props.selected}}
      disabled={props.disabled}
      onPress={props.onPress}
      style={({pressed}) => [
        styles.button,
        kind === 'hero' && styles.hero,
        props.wide && styles.wide,
        {
          backgroundColor: filled ? c.primary : c.surface,
          borderColor: filled ? c.primary : c.line,
          opacity: props.disabled ? 0.45 : pressed ? 0.85 : 1,
        },
      ]}>
      <Text
        style={[
          styles.buttonText,
          kind === 'hero' && styles.heroText,
          {color: filled ? c.onPrimary : c.text, fontWeight: filled ? '600' : '400'},
        ]}>
        {props.title}
      </Text>
    </Pressable>
  );
}

export function Screen(props: {children: React.ReactNode; center?: boolean}) {
  const c = useColors();
  // A navigation header already covers the status bar; add the top inset only without one.
  const headerShown = useContext(HeaderShownContext);
  return (
    <SafeAreaView edges={headerShown ? ['left', 'right'] : ['top', 'left', 'right']} style={[styles.flex, {backgroundColor: c.bg}]}>
      <ScrollView contentContainerStyle={[styles.screen, props.center && styles.center]}>{props.children}</ScrollView>
    </SafeAreaView>
  );
}

export function H2(props: {children: React.ReactNode; center?: boolean}) {
  const c = useColors();
  return (
    <Text accessibilityRole="header" style={[styles.h2, {color: c.text}, props.center && styles.textCenter]}>
      {props.children}
    </Text>
  );
}

export function Body(props: {children: React.ReactNode; muted?: boolean; bold?: boolean; color?: string; center?: boolean}) {
  const c = useColors();
  return (
    <Text
      style={[
        styles.body,
        {color: props.color ?? (props.muted ? c.muted : c.text)},
        props.bold && styles.bold,
        props.center && styles.textCenter,
      ]}>
      {props.children}
    </Text>
  );
}

export function Card(props: {children: React.ReactNode; style?: ViewStyle}) {
  const c = useColors();
  return <View style={[styles.card, {backgroundColor: c.surface, borderColor: c.line}, props.style]}>{props.children}</View>;
}

/** A card row: title, optional detail line, optional action on the right. */
export function Row(props: {title: string; detail?: string; detailColor?: string; right?: React.ReactNode; last?: boolean}) {
  const c = useColors();
  return (
    <View style={[styles.row, {borderBottomColor: c.line}, props.last && styles.noBorder]}>
      <View style={styles.flex}>
        <Body bold>{props.title}</Body>
        {props.detail ? <Body color={props.detailColor ?? c.muted}>{props.detail}</Body> : null}
      </View>
      {props.right}
    </View>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  screen: {padding: 18, paddingTop: 24, gap: 14, flexGrow: 1},
  center: {justifyContent: 'center'},
  button: {
    minHeight: minTarget,
    minWidth: minTarget,
    borderRadius: radius.s,
    borderWidth: 1,
    paddingHorizontal: 14,
    alignItems: 'center',
    justifyContent: 'center',
  },
  hero: {minHeight: 120, borderRadius: radius.l},
  wide: {alignSelf: 'stretch'},
  buttonText: {fontSize: 16},
  heroText: {fontSize: 20},
  h2: {fontSize: 24, fontWeight: '600', marginVertical: 4},
  body: {fontSize: 15, lineHeight: 21},
  bold: {fontWeight: '600'},
  textCenter: {textAlign: 'center'},
  card: {borderWidth: 1, borderRadius: radius.card, overflow: 'hidden'},
  row: {flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 12, paddingHorizontal: 14, borderBottomWidth: 1},
  noBorder: {borderBottomWidth: 0},
});
