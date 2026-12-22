// M-11 History: same filters as desktop D-07 (All, Sent, Received, Failed) and search by name (UC-17).
import React, {useCallback, useEffect, useState} from 'react';
import {ActivityIndicator, StyleSheet, TextInput, View} from 'react-native';
import {useFocusEffect, useNavigation} from '@react-navigation/native';
import {Body, Button, Card, H2, Screen} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {filterHistory, historyStatus, transferTitle, type HistoryFilter} from '../format';
import type {HistoryEntry} from '../native/NativeCopyFerryEngine';
import {errorText, t, type StringKey} from '../strings';
import {minTarget, radius, useColors} from '../theme';

const FILTERS: [HistoryFilter, StringKey][] = [
  ['all', 'hAll'],
  ['sent', 'hSent'],
  ['received', 'hReceived'],
  ['failed', 'hFailed'],
];

export function HistoryScreen() {
  const c = useColors();
  const {historyVersion} = useEngine();
  const navigation = useNavigation<{navigate: (tab: 'Home') => void}>();
  const [list, setList] = useState<HistoryEntry[] | null>(null);
  const [failed, setFailed] = useState(false);
  const [filter, setFilter] = useState<HistoryFilter>('all');
  const [search, setSearch] = useState('');
  const [note, setNote] = useState<string | null>(null);

  const load = useCallback(() => {
    Engine.getHistory()
      .then(l => {
        setList(l);
        setFailed(false);
      })
      .catch(() => setFailed(true));
  }, []);
  useEffect(load, [load, historyVersion]);
  // Also on every visit, so "Today" stays right after midnight; the note belongs to the last visit.
  useFocusEffect(
    useCallback(() => {
      load();
      setNote(null);
    }, [load]),
  );

  const open = (h: HistoryEntry) =>
    Engine.openHistory(h.id).then(
      () => setNote(null),
      (e: any) => setNote(errorText(e?.code, 'err_FAILED') ?? null),
    );

  const retry = (h: HistoryEntry) =>
    Engine.retryTransfer(h.id).then(
      n => (n > 0 ? navigation.navigate('Home') : setNote(t('retryGone'))), // progress shows on Home
      (e: any) => setNote(t(e?.code === 'NOT_CONNECTED' ? 'res_NOT_CONNECTED' : 'err_FAILED')),
    );

  const shown = list ? filterHistory(list, filter, search) : [];

  return (
    <Screen>
      <H2>{t('history')}</H2>
      <TextInput
        value={search}
        onChangeText={setSearch}
        placeholder={t('search')}
        placeholderTextColor={c.muted}
        accessibilityLabel={t('search')}
        autoCorrect={false}
        returnKeyType="search"
        style={[styles.input, {color: c.text, backgroundColor: c.surface, borderColor: c.line}]}
      />
      <View style={styles.filters}>
        {FILTERS.map(([id, label]) => (
          <Button key={id} title={t(label)} kind={filter === id ? 'primary' : 'normal'} selected={filter === id} onPress={() => setFilter(id)} />
        ))}
      </View>
      {note ? <Body color={c.bad}>{note}</Body> : null}

      {failed ? (
        <Body color={c.bad}>{t('err_FAILED')}</Body>
      ) : list === null ? (
        <ActivityIndicator color={c.primary} />
      ) : shown.length === 0 ? (
        <Body muted>{t(list.length === 0 ? 'historyEmpty' : 'historyNoMatch')}</Body>
      ) : (
        <Card>
          {shown.map((h, i) => {
            const title = transferTitle(h);
            return (
              <View key={h.id} style={[styles.row, {borderBottomColor: c.line}, i === shown.length - 1 && styles.noBorder]}>
                <Body bold>{title}</Body>
                <Body color={h.state === 'failed' ? c.bad : c.muted}>{historyStatus(h)}</Body>
                <View style={styles.actions}>
                  {!h.outgoing && h.state === 'done' ? <Button title={t('open')} hint={title} onPress={() => open(h)} /> : null}
                  {h.outgoing && h.state !== 'done' ? <Button title={t('retry')} hint={title} onPress={() => retry(h)} /> : null}
                  <Button title={t('remove')} hint={title} onPress={() => Engine.removeHistory(h.id)} />
                </View>
              </View>
            );
          })}
        </Card>
      )}
    </Screen>
  );
}

const styles = StyleSheet.create({
  input: {minHeight: minTarget, borderWidth: 1, borderRadius: radius.s, paddingHorizontal: 12, fontSize: 16},
  filters: {flexDirection: 'row', flexWrap: 'wrap', gap: 8},
  row: {paddingVertical: 12, paddingHorizontal: 14, borderBottomWidth: 1, gap: 6},
  noBorder: {borderBottomWidth: 0},
  actions: {flexDirection: 'row', gap: 8},
});
