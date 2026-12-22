import React, {useEffect, useRef} from 'react';
import {AppState, Pressable, StyleSheet, Text, View} from 'react-native';
import {DarkTheme, DefaultTheme, NavigationContainer} from '@react-navigation/native';
import {createNativeStackNavigator} from '@react-navigation/native-stack';
import {createBottomTabNavigator, type BottomTabBarProps} from '@react-navigation/bottom-tabs';
import {SafeAreaProvider, useSafeAreaInsets} from 'react-native-safe-area-context';
import {Icon, kindOf, type IconName} from './src/components/Icon';
import {OverlayHost, Sheet, ui} from './src/components/Overlay';
import {Engine, useEngine} from './src/engine';
import type {RootStack, Tabs} from './src/navigation';
import {usePref} from './src/prefs';
import {ClipsScreen} from './src/screens/ClipsScreen';
import {DevicesScreen} from './src/screens/DevicesScreen';
import {HistoryScreen} from './src/screens/HistoryScreen';
import {HomeScreen} from './src/screens/HomeScreen';
import {PairScreen} from './src/screens/PairScreen';
import {PermissionsScreen} from './src/screens/PermissionsScreen';
import {SettingsScreen} from './src/screens/SettingsScreen';
import {WelcomeScreen} from './src/screens/WelcomeScreen';
import {t} from './src/strings';
import {font, ThemeProvider, useTheme} from './src/theme';

const Stack = createNativeStackNavigator<RootStack>();
const Tab = createBottomTabNavigator<Tabs>();

const TAB_ICONS: Record<keyof Tabs, IconName> = {Home: 'home', Clips: 'clip', History: 'history', Settings: 'settings'};

/** Four tabs: icon over label, the current one in the accent. */
function TabBar({state, navigation, descriptors}: BottomTabBarProps) {
  const {c} = useTheme();
  const insets = useSafeAreaInsets();
  return (
    <View accessibilityRole="tablist" style={[styles.tabs, {backgroundColor: c.bg, borderTopColor: c.line, paddingBottom: insets.bottom}]}>
      {state.routes.map((route, i) => {
        const on = state.index === i;
        const color = on ? c.accent : c.nav;
        const label = descriptors[route.key].options.title ?? route.name;
        return (
          <Pressable
            key={route.key}
            accessibilityRole="tab"
            accessibilityState={{selected: on}}
            accessibilityLabel={label}
            onPress={() => {
              const e = navigation.emit({type: 'tabPress', target: route.key, canPreventDefault: true});
              if (!on && !e.defaultPrevented) navigation.navigate(route.name);
            }}
            style={styles.tab}>
            <Icon name={TAB_ICONS[route.name as keyof Tabs]} size={22} color={color} />
            <Text style={[on ? font.bold : font.semi, styles.tabText, {color}]}>{label}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

const renderTabBar = (p: BottomTabBarProps) => <TabBar {...p} />;

function MainTabs() {
  return (
    <Tab.Navigator tabBar={renderTabBar} screenOptions={{headerShown: false}}>
      <Tab.Screen name="Home" component={HomeScreen} options={{title: t('home')}} />
      <Tab.Screen name="Clips" component={ClipsScreen} options={{title: t('clips')}} />
      <Tab.Screen name="History" component={HistoryScreen} options={{title: t('history')}} />
      <Tab.Screen name="Settings" component={SettingsScreen} options={{title: t('settings')}} />
    </Tab.Navigator>
  );
}

/** Accept files: Ask every time. The oldest offer waiting for an answer; the engine rejects it after 60 s. */
function AskSheet() {
  const s = useEngine();
  const [hide] = usePref('hideNames');
  const offer = s.transfers.find(x => x.asking);
  const pc = s.pcs.find(p => p.status === 'connected')?.name ?? s.pcs[0]?.name ?? '';
  const spec = offer ? {
    title: offer.fileCount === 1 ? t('askTitleOne') : t('askTitle', {count: String(offer.fileCount)}),
    body: t('askBody', {pc, names: hide === 'on' ? t('askHidden') : offer.name}),
    ok: t('accept'),
    cancel: t('reject'),
  } : null;
  return <Sheet spec={spec} onAnswer={ok => offer && Engine.answerOffer(offer.id, ok)} />;
}

/** Files arriving drop in from the top when they finish. */
function useArrivals() {
  const s = useEngine();
  const seen = useRef(new Set(s.transfers.filter(x => x.state === 'done').map(x => x.id)));
  useEffect(() => {
    for (const x of s.transfers) {
      if (x.incoming && x.state === 'done' && !seen.current.has(x.id)) {
        seen.current.add(x.id);
        ui.fly(kindOf(x.name, x.fileCount), 'in');
      }
    }
  }, [s.transfers]);
}

function Root() {
  const {c, dark} = useTheme();
  const engine = useEngine();
  const paired = engine.pcs.length > 0;
  useArrivals();

  // With "Stay connected in background" off, the connection stops when the app leaves the screen.
  useEffect(() => {
    Engine.appVisible(AppState.currentState === 'active');
    const sub = AppState.addEventListener('change', st => st !== 'inactive' && Engine.appVisible(st === 'active'));
    return () => sub.remove();
  }, []);

  const base = dark ? DarkTheme : DefaultTheme;
  const navTheme = {...base, colors: {...base.colors, background: c.bg, card: c.bg, text: c.text, border: c.line, primary: c.accent}};
  return (
    <>
      <NavigationContainer theme={navTheme}>
        {/* Unpaired: onboarding. Paired: main app. Pairing or unpairing swaps them. */}
        <Stack.Navigator screenOptions={{headerShown: false, animation: 'fade_from_bottom', contentStyle: {backgroundColor: c.bg}}}>
          {paired ? (
            <>
              <Stack.Screen name="Main" component={MainTabs} />
              <Stack.Screen name="Devices" component={DevicesScreen} />
              <Stack.Screen name="Pair" component={PairScreen} />
            </>
          ) : (
            <>
              <Stack.Screen name="Welcome" component={WelcomeScreen} />
              <Stack.Screen name="Permissions" component={PermissionsScreen} />
              <Stack.Screen name="FirstPair" component={PairScreen} />
            </>
          )}
        </Stack.Navigator>
      </NavigationContainer>
      {paired ? <AskSheet /> : null}
      <OverlayHost />
    </>
  );
}

export default function App() {
  return (
    <SafeAreaProvider>
      <ThemeProvider>
        <Root />
      </ThemeProvider>
    </SafeAreaProvider>
  );
}

const styles = StyleSheet.create({
  tabs: {flexDirection: 'row', borderTopWidth: 1},
  tab: {flex: 1, minHeight: 64, alignItems: 'center', justifyContent: 'center', gap: 3},
  tabText: {fontSize: 11.5},
});
