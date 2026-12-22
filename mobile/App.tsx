import React from 'react';
import {StatusBar, Text, useColorScheme} from 'react-native';
import {DarkTheme, DefaultTheme, NavigationContainer} from '@react-navigation/native';
import {createNativeStackNavigator} from '@react-navigation/native-stack';
import {createBottomTabNavigator} from '@react-navigation/bottom-tabs';
import {SafeAreaProvider} from 'react-native-safe-area-context';
import {useEngine} from './src/engine';
import type {RootStack} from './src/navigation';
import {ClipboardScreen} from './src/screens/ClipboardScreen';
import {DevicesScreen} from './src/screens/DevicesScreen';
import {HistoryScreen} from './src/screens/HistoryScreen';
import {HomeScreen} from './src/screens/HomeScreen';
import {PairScreen} from './src/screens/PairScreen';
import {PermissionsScreen} from './src/screens/PermissionsScreen';
import {SettingsScreen} from './src/screens/SettingsScreen';
import {WelcomeScreen} from './src/screens/WelcomeScreen';
import {t} from './src/strings';
import {useColors} from './src/theme';

const Stack = createNativeStackNavigator<RootStack>();
const Tab = createBottomTabNavigator();

/** Home, History, Settings tabs (M-05, M-11, M-12). Text labels only, as in the UI reference. */
function MainTabs() {
  const c = useColors();
  return (
    <Tab.Navigator
      screenOptions={{
        headerShown: false,
        tabBarIcon: () => null,
        tabBarIconStyle: {display: 'none'},
        tabBarActiveTintColor: c.primary,
        tabBarInactiveTintColor: c.muted,
        tabBarStyle: {backgroundColor: c.surface, borderTopColor: c.line},
        tabBarLabel: ({color, children}) => <Text style={{color, fontSize: 15, fontWeight: '600'}}>{children}</Text>,
      }}>
      <Tab.Screen name="Home" component={HomeScreen} options={{title: t('home')}} />
      <Tab.Screen name="History" component={HistoryScreen} options={{title: t('history')}} />
      <Tab.Screen name="Settings" component={SettingsScreen} options={{title: t('settings')}} />
    </Tab.Navigator>
  );
}

export default function App() {
  const dark = useColorScheme() === 'dark';
  const c = useColors();
  const engine = useEngine();
  const paired = engine.pcs.length > 0;
  const navTheme = {
    ...(dark ? DarkTheme : DefaultTheme),
    colors: {...(dark ? DarkTheme : DefaultTheme).colors, background: c.bg, card: c.surface, text: c.text, border: c.line, primary: c.primary},
  };

  return (
    <SafeAreaProvider>
      <StatusBar barStyle={dark ? 'light-content' : 'dark-content'} />
      <NavigationContainer theme={navTheme}>
        {/* Unpaired: onboarding (UC-01). Paired: main app. Pairing or unpairing swaps them. */}
        <Stack.Navigator screenOptions={{headerShown: false}}>
          {paired ? (
            <>
              <Stack.Screen name="Main" component={MainTabs} />
              <Stack.Screen name="Devices" component={DevicesScreen} options={{headerShown: true, title: t('devices')}} />
              <Stack.Screen name="Clipboard" component={ClipboardScreen} options={{headerShown: true, title: t('clipboard')}} />
              <Stack.Screen name="Pair" component={PairScreen} options={{headerShown: true, title: ''}} />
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
    </SafeAreaProvider>
  );
}
