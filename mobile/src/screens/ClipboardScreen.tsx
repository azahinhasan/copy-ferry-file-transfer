// M-10 Clipboard. Reading happens only while the app is on screen (Android rule, SPEC section 10).
import React, {useState} from 'react';
import {StyleSheet, View} from 'react-native';
import {Body, Button, Card, Screen} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {ago} from '../format';
import {t, type StringKey} from '../strings';
import {useColors} from '../theme';

export function ClipboardScreen() {
  const c = useColors();
  const s = useEngine();
  const [note, setNote] = useState<{text: string; bad: boolean} | null>(null);

  const send = async () => {
    const r = await Engine.sendClipboard();
    setNote({text: t(`res_${r}` as StringKey), bad: r !== 'SENT'});
  };

  return (
    <Screen>
      <Button kind="primary" title={t('sendMyClipboard')} onPress={send} disabled={s.status !== 'connected'} />
      {note ? <Body color={note.bad ? c.bad : c.muted}>{note.text}</Body> : null}
      <Body muted>{t('clipHint')}</Body>
      {s.clips.length === 0 ? (
        <Body muted>{t('clipEmpty')}</Body>
      ) : (
        <Card>
          {s.clips.map((clip, i) => (
            <View key={clip.id} style={[styles.row, {borderBottomColor: c.line}, i === s.clips.length - 1 && styles.noBorder]}>
              <Body>{clip.text.length > 300 ? clip.text.slice(0, 300) + '…' : clip.text}</Body>
              <Body muted>{t(clip.fromPc ? 'clipFromPc' : 'clipSent', {when: ago(clip.at)})}</Body>
              <View style={styles.actions}>
                <Button
                  title={t('copy')}
                  hint={clip.text.slice(0, 60)}
                  onPress={() => {
                    Engine.copyClip(clip.id);
                    setNote({text: t('clipCopied'), bad: false});
                  }}
                />
                <Button title={t('delete')} hint={clip.text.slice(0, 60)} onPress={() => Engine.deleteClip(clip.id)} />
              </View>
            </View>
          ))}
        </Card>
      )}
    </Screen>
  );
}

const styles = StyleSheet.create({
  row: {paddingVertical: 12, paddingHorizontal: 14, borderBottomWidth: 1, gap: 6},
  noBorder: {borderBottomWidth: 0},
  actions: {flexDirection: 'row', gap: 8},
});
