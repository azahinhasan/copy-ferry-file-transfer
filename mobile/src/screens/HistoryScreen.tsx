// History: search, hide names, filters All / Sent / Received / Failed, grouped by Today, Yesterday, then date.
import React, {useState} from 'react';
import {ActivityIndicator, Pressable, SectionList, StyleSheet, Text, View} from 'react-native';
import {FileRow} from '../components/FileRow';
import {Empty, Field, IconButton, Screen, Section, Title} from '../components/ui';
import {byDay, filterHistory, savedRow, type HistoryFilter} from '../format';
import {useEngine} from '../engine';
import {confirmClearAll, rowMenu, rowPress, useHistory} from '../history';
import {useSwitch} from '../prefs';
import {t, type StringKey} from '../strings';
import {font, minTarget, radius, useColors} from '../theme';

const FILTERS: [HistoryFilter, StringKey][] = [['all', 'hAll'], ['sent', 'hSent'], ['received', 'hReceived'], ['failed', 'hFailed']];

export function HistoryScreen() {
  const c = useColors();
  const {list: all} = useHistory();
  const {transfers, active} = useEngine();
  // Only the active PC (picked on the device chip).
  const list = all?.filter(h => h.pcId === active) ?? null;
  const [hide, setHide] = useSwitch('hideNames');
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState<HistoryFilter>('all');
  const sections = list ? byDay(filterHistory(list, filter, search)) : [];

  const header = (
    <View>
      <Title>{t('history')}</Title>
      <View style={styles.tools}>
        <Field label={t('search')} placeholder={t('search')} value={search} onChangeText={setSearch} autoCorrect={false} returnKeyType="search" />
        <IconButton name="eye" label={t('hideNames')} active={hide} onPress={() => setHide(!hide)} />
        <IconButton name="trash" label={t('clearAllHistory')} disabled={!list?.length && !transfers.some(x => x.state !== 'waiting' && x.state !== 'transferring')} onPress={() => confirmClearAll(transfers)} />
      </View>
      <View style={styles.filters} accessibilityRole="radiogroup">
        {FILTERS.map(([id, label]) => {
          const on = filter === id;
          return (
            <Pressable key={id} accessibilityRole="radio" accessibilityState={{checked: on}} onPress={() => setFilter(id)}
              style={[styles.filter, on && {backgroundColor: c.text}]}>
              <Text style={[font.semi, styles.filterText, {color: on ? c.bg : c.muted}]}>{t(label)}</Text>
            </Pressable>
          );
        })}
      </View>
    </View>
  );

  return (
    <Screen scroll={false}>
      <SectionList
        sections={sections}
        keyExtractor={h => h.id}
        ListHeaderComponent={header}
        keyboardShouldPersistTaps="handled"
        stickySectionHeadersEnabled={false}
        contentContainerStyle={styles.list}
        renderSectionHeader={({section}) => <Section>{section.title}</Section>}
        renderItem={({item}) => <FileRow {...savedRow(item)} hideName={hide} slide={false} onPress={rowPress} onMenu={rowMenu} />}
        ListEmptyComponent={
          list === null ? <ActivityIndicator color={c.accent} style={styles.loading} />
          : list.length === 0 ? <Empty icon="history" title={t('historyNoneTitle')} hint={t('historyNoneHint')} />
          : <Empty icon="history" title={t('historyEmptyTitle')} hint={t('historyEmptyHint')} />
        }
      />
    </Screen>
  );
}

const styles = StyleSheet.create({
  list: {paddingBottom: 110},
  tools: {flexDirection: 'row', alignItems: 'center', gap: 6},
  filters: {flexDirection: 'row', flexWrap: 'wrap', gap: 4, marginTop: 10},
  filter: {minHeight: minTarget, paddingHorizontal: 14, borderRadius: radius, justifyContent: 'center'},
  filterText: {fontSize: 14},
  loading: {marginTop: 40},
});
