// M-05 Home, send / M-06 Home, offline. Send files opens the system picker, then sends at once.
import React, {useState} from 'react';
import {Linking, StyleSheet, View} from 'react-native';
import {Body, Button, Card, H2, Row, Screen} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {percent, transferStatus, transferTitle} from '../format';
import type {TransferState} from '../native/NativeCopyFerryEngine';
import {errorText, t, type StringKey} from '../strings';
import {radius, useColors} from '../theme';

/** Shortcuts under Send files: each opens the picker already filtered. */
const KINDS: {kind: string; label: StringKey}[] = [
  {kind: 'photos', label: 'photos'},
  {kind: 'videos', label: 'videos'},
  {kind: 'documents', label: 'documents'},
  {kind: 'audio', label: 'audio'},
];

export function HomeScreen() {
  const c = useColors();
  const s = useEngine();
  const connected = s.status === 'connected';
  const [note, setNote] = useState<{text: string; bad: boolean} | null>(null);
  const engineMessage = errorText(s.error);

  const pick = async (kind: string) => {
    setNote(null);
    try {
      const n = await Engine.pickAndSend(kind);
      if (n > 0) setNote({text: t('pickedSending', {count: String(n)}), bad: false});
    } catch (e: any) {
      setNote({text: errorText(e?.code ?? 'FAILED', 'err_FAILED') ?? '', bad: true});
    }
  };

  const sendClipboard = async () => {
    const r = await Engine.sendClipboard();
    setNote({text: t(`res_${r}` as StringKey), bad: r !== 'SENT'});
  };

  return (
    <Screen>
      <H2>{t('appName')}</H2>
      <Card>
        {s.pcs.map((pc, i) => (
          <Row
            key={pc.id}
            title={pc.name}
            last={i === s.pcs.length - 1}
            detail={pc.status === 'connected' ? t('connected') : pc.status === 'connecting' ? t('connecting') : t('offline')}
            detailColor={pc.status === 'connected' ? c.ok : pc.status === 'offline' ? c.bad : c.muted}
          />
        ))}
      </Card>
      {engineMessage ? (
        <View accessibilityLiveRegion="polite" style={styles.gap}>
          <Body color={c.bad}>{engineMessage}</Body>
          {s.error === 'LOCAL_NETWORK_DENIED' ? <Button title={t('openSettings')} onPress={() => Linking.openSettings()} /> : null}
        </View>
      ) : null}

      {/* Send stays disabled until connected (M-06). */}
      <Button kind="hero" title={t('sendFiles')} hint={t('sendHint')} disabled={!connected} onPress={() => pick('any')} />
      <View style={styles.kinds}>
        {KINDS.map(k => (
          <View key={k.kind} style={styles.kind}>
            <Button title={t(k.label)} disabled={!connected} onPress={() => pick(k.kind)} />
          </View>
        ))}
      </View>
      {connected ? (
        <Button wide title={t('sendClipboard')} onPress={sendClipboard} />
      ) : (
        <Button wide title={t('tryAgain')} onPress={() => Engine.reconnect()} />
      )}
      {note ? (
        <Body color={note.bad ? c.bad : c.muted}>
          {note.text}
        </Body>
      ) : null}

      {s.transfers.length > 0 ? (
        <>
          <View style={styles.header}>
            <Body bold>{t('recent')}</Body>
            <Button title={t('clearFinished')} onPress={() => Engine.clearFinished()} />
          </View>
          <Card>
            {s.transfers.map((tr, i) => (
              <TransferRow key={tr.id} tr={tr} last={i === s.transfers.length - 1} />
            ))}
          </Card>
          <Body muted>{t('savedTo')}</Body>
        </>
      ) : null}
    </Screen>
  );
}

function TransferRow({tr, last}: {tr: TransferState; last: boolean}) {
  const c = useColors();
  const active = tr.state === 'waiting' || tr.state === 'transferring';
  const title = transferTitle(tr);
  const [openError, setOpenError] = useState<string | null>(null);

  const open = () => Engine.openTransfer(tr.id).catch((e: any) => setOpenError(errorText(e?.code, 'err_FAILED')));

  return (
    <View style={[styles.row, {borderBottomColor: c.line}, last && styles.noBorder]}>
      <View style={styles.rowTop}>
        <View style={styles.flex}>
          <Body bold>{title}</Body>
          <Body color={tr.state === 'failed' ? c.bad : c.muted}>{openError ?? transferStatus(tr)}</Body>
        </View>
        {active ? <Button title={t('cancel')} hint={title} onPress={() => Engine.cancelTransfer(tr.id)} /> : null}
        {tr.canOpen ? <Button title={t('open')} hint={title} onPress={open} /> : null}
      </View>
      {active ? (
        <View
          style={[styles.track, {backgroundColor: c.line}]}
          accessibilityRole="progressbar"
          accessibilityLabel={title}
          accessibilityValue={{min: 0, max: 100, now: percent(tr)}}>
          <View style={[styles.fill, {backgroundColor: c.primary, width: `${percent(tr)}%`}]} />
        </View>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  flex: {flex: 1},
  gap: {gap: 8},
  kinds: {flexDirection: 'row', flexWrap: 'wrap', marginHorizontal: -4, marginTop: -4},
  kind: {width: '50%', padding: 4},
  header: {flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', marginTop: 4},
  row: {paddingVertical: 12, paddingHorizontal: 14, borderBottomWidth: 1, gap: 8},
  rowTop: {flexDirection: 'row', alignItems: 'center', gap: 8},
  noBorder: {borderBottomWidth: 0},
  track: {height: 6, borderRadius: radius.s, overflow: 'hidden'},
  fill: {height: 6},
});
