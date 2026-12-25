// Clips: type and send, Sync clipboard, then Pinned and Recent. Tap a clip to copy it; delete offers Undo.
import React, {useState} from 'react';
import {Pressable, StyleSheet, Text, View} from 'react-native';
import Animated, {FadeInUp, LayoutAnimationConfig} from 'react-native-reanimated';
import {Icon} from '../components/Icon';
import {ui} from '../components/Overlay';
import {Button, Empty, Field, IconButton, Screen, Section, SetRow, Switch, Title} from '../components/ui';
import {activePc, Engine, useEngine} from '../engine';
import {ago} from '../format';
import type {ClipState} from '../native/NativeCopyFerryEngine';
import {useSwitch} from '../prefs';
import {t, type StringKey} from '../strings';
import {out, radius, type, useColors} from '../theme';

export function ClipsScreen() {
  const s = useEngine();
  const [text, setText] = useState('');
  const [sync, setSync] = useSwitch('clipSync');
  const [deleted, setDeleted] = useState<Set<string>>(new Set());
  const target = activePc(s);
  const connected = target?.status === 'connected';
  const pc = target?.name ?? '';
  // Only the active PC's clips; older clips without a PC show for every PC.
  const clips = s.clips.filter(x => !deleted.has(x.id) && (x.pcId === '' || x.pcId === s.active));
  const pinned = clips.filter(x => x.pinned);
  const recent = clips.filter(x => !x.pinned);

  const send = () => {
    const r = Engine.sendText(text);
    if (r === 'SENT') {
      setText('');
      ui.fly('clip', 'out');
    }
    ui.toast(t(`res_${r}` as StringKey, {pc}));
  };

  // Deleted for good when the Undo toast runs out.
  const remove = (id: string) => {
    setDeleted(d => new Set(d).add(id));
    ui.toast(t('clipDeleted'), {
      action: t('undo'),
      onAction: () => setDeleted(d => {
        const n = new Set(d);
        n.delete(id);
        return n;
      }),
      onExpired: () => Engine.deleteClip(id),
    });
  };

  const rows = (list: ClipState[]) => list.map(x => <ClipRow key={x.id} clip={x} pc={pc} onDelete={remove} />);

  return (
    <Screen>
      <Title>{t('clipboard')}</Title>
      <View style={styles.form}>
        <Field label={t('clipField')} placeholder={t('clipField')} value={text} onChangeText={setText} returnKeyType="send" onSubmitEditing={() => text.trim() && send()} />
        <Button kind="fill" title={t('send')} disabled={!connected || !text.trim()} onPress={send} />
      </View>
      <SetRow title={t('syncClipboard')} hint={t('syncHint')} right={<Switch label={t('syncClipboard')} value={sync} onChange={setSync} />} />
      <LayoutAnimationConfig skipEntering>
        {pinned.length ? <><Section>{t('pinned')}</Section>{rows(pinned)}</> : null}
        {recent.length ? <><Section>{t('recent')}</Section>{rows(recent)}</> : null}
      </LayoutAnimationConfig>
      {clips.length === 0 ? <Empty icon="clip" title={t('clipsEmptyTitle')} hint={t('clipsEmptyHint')} /> : null}
    </Screen>
  );
}

function ClipRow({clip, pc, onDelete}: {clip: ClipState; pc: string; onDelete: (id: string) => void}) {
  const c = useColors();
  const [hide] = useSwitch('hideNames');
  const from = clip.fromPc ? t('clipFromPc', {pc, when: ago(clip.at)}) : t('clipFromPhone', {when: ago(clip.at)});
  const shown = hide ? t('clipHidden') : clip.text;
  return (
    <Animated.View entering={FadeInUp.duration(450).easing(out)} style={[styles.row, {borderBottomColor: c.line}]}>
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${shown}, ${from}`}
        onPress={() => {
          Engine.copyClip(clip.id);
          ui.toast(t('copied'));
        }}
        style={({pressed}) => [styles.go, pressed && {backgroundColor: c.tint}]}>
        <Icon name={/^https?:\/\//i.test(clip.text) ? 'link' : 'clip'} size={22} />
        <View style={styles.text}>
          <Text numberOfLines={2} style={[type.rowTitle, {color: hide ? c.muted : c.text}]}>{shown}</Text>
          <Text numberOfLines={1} style={[type.small, {color: c.muted}]}>{from}</Text>
        </View>
      </Pressable>
      <IconButton name="pin" label={clip.pinned ? t('unpinClip') : t('pinClip')} active={clip.pinned} onPress={() => Engine.pinClip(clip.id, !clip.pinned)} />
      <IconButton name="x" label={t('deleteClip')} onPress={() => onDelete(clip.id)} />
    </Animated.View>
  );
}

const styles = StyleSheet.create({
  form: {flexDirection: 'row', gap: 10, alignItems: 'center', marginBottom: 6},
  row: {flexDirection: 'row', alignItems: 'center', gap: 4, borderBottomWidth: 1},
  go: {flex: 1, minWidth: 0, flexDirection: 'row', alignItems: 'center', gap: 14, minHeight: 62, paddingVertical: 8, paddingHorizontal: 4, borderRadius: radius},
  text: {flex: 1, minWidth: 0},
});
