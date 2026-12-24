// Settings: Appearance, Files, General, Privacy, Updates, then the paired PC.
import React, {useState} from 'react';
import {Linking, StyleSheet, View} from 'react-native';
import {Button, Chip, Screen, Section, Seg, SetRow, Switch, Title} from '../components/ui';
import {Engine, useEngine} from '../engine';
import {confirmClearAll} from '../history';
import type {UpdateInfo} from '../native/NativeCopyFerryEngine';
import {usePref, useSwitch} from '../prefs';
import {t} from '../strings';
import {THEMES, useTheme, type ThemeMode} from '../theme';

const THEME_LABELS = {system: 'themeSystem', light: 'themeLight', dark: 'themeDark', warm: 'themeWarm'} as const;

export function SettingsScreen() {
  const {mode, setMode} = useTheme();
  const s = useEngine();
  const [accept, setAccept] = usePref('acceptFiles');
  const [atOnce, setAtOnce] = usePref('parallel');
  const [after, setAfter] = usePref('afterAdding');
  const [background, setBackground] = useSwitch('background');
  const [boot, setBoot] = useSwitch('bootConnect');
  const [notify, setNotify] = useSwitch('notifications');
  const [hide, setHide] = useSwitch('hideNames');

  const clear = () => confirmClearAll(s.transfers);

  return (
    <Screen>
      <Title>{t('settings')}</Title>

      <Section>{t('appearance')}</Section>
      <SetRow wide title={t('theme')} right={
        <Seg label={t('theme')} value={mode} onChange={(m: ThemeMode) => setMode(m)} options={THEMES.map(id => ({id, label: t(THEME_LABELS[id])}))} />
      } />

      <Section>{t('files')}</Section>
      <SetRow title={t('saveTo')} hint={t('saveFolder')} right={<Button kind="small" title={t('open')} hint={t('saveFolder')} onPress={() => Engine.openDownloads().catch(() => {})} />} />
      <SetRow wide title={t('acceptFiles')} right={
        <Seg label={t('acceptFiles')} value={accept} onChange={setAccept} options={[{id: 'always', label: t('acceptAlways')}, {id: 'ask', label: t('acceptAsk')}]} />
      } />
      <SetRow wide title={t('afterAdding')} hint={t('afterAddingHint')} right={
        <Seg label={t('afterAdding')} value={after} onChange={setAfter} options={[{id: 'send', label: t('afterSend')}, {id: 'review', label: t('afterReview')}]} />
      } />
      <SetRow wide title={t('atOnce')} hint={t('atOnceHint')} right={
        <Seg label={t('atOnce')} value={atOnce} onChange={setAtOnce} options={['1', '2', '3', '4'].map(id => ({id, label: id}))} />
      } />

      <Section>{t('general')}</Section>
      <SetRow title={t('background')} hint={t('backgroundHint')} right={<Switch label={t('background')} value={background} onChange={setBackground} />} />
      <SetRow title={t('bootConnect')} hint={t('bootConnectHint')} right={<Switch label={t('bootConnect')} value={boot} onChange={setBoot} />} />
      <SetRow title={t('notifications')} hint={t('notificationsHint')} right={<Switch label={t('notifications')} value={notify} onChange={setNotify} />} />

      <Section>{t('privacy')}</Section>
      <SetRow title={t('hideNames')} hint={t('hideNamesHint')} right={<Switch label={t('hideNames')} value={hide} onChange={setHide} />} />
      <SetRow title={t('historyRow')} hint={t('historyKept')} right={<Button kind="small" title={t('clear')} hint={t('historyRow')} onPress={clear} />} />

      <Updates />

      <Section>{t('devices')}</Section>
      <View style={styles.chip}><Chip /></View>
    </Screen>
  );
}

const RELEASES_PAGE = 'https://github.com/azahinhasan/copy-ferry-file-transfer/releases/latest';

/** First tap checks GitHub; once a newer release is found, the next tap downloads it and opens Android's installer. */
function Updates() {
  const [version] = useState(() => Engine.getVersion());
  const [update, setUpdate] = useState<UpdateInfo | null>(null);
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);

  const run = async () => {
    setBusy(true);
    setNote(update?.newer ? t('downloadingUpdate') : t('checking'));
    try {
      if (!update?.newer) {
        const info = await Engine.checkUpdate();
        setUpdate(info);
        setNote(!info.latest ? t('noRelease') : info.newer ? t('updateReady', {v: info.latest}) : t('upToDate'));
      } else {
        await Engine.installUpdate();
        setNote(t('updateInstaller'));
      }
    } catch (e) {
      const code = (e as {code?: string}).code;
      // The release lacks the file this version asks for (it was renamed): fetch it from the page instead.
      if (code === 'MISSING') Linking.openURL(RELEASES_PAGE);
      setNote(code === 'CORRUPT' || code === 'INSTALL_NOT_ALLOWED' || code === 'MISSING' ? t(`upd_${code}`) : t('upd_OFFLINE'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <Section>{t('updates')}</Section>
      <SetRow title={t('version', {v: version})} hint={note || undefined} right={
        <Button kind="small" title={update?.newer ? t('updateTo', {v: update.latest}) : t('checkUpdates')} disabled={busy} onPress={run} />
      } />
    </>
  );
}

const styles = StyleSheet.create({chip: {marginTop: 8}});
