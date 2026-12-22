import type {NativeStackScreenProps} from '@react-navigation/native-stack';

export type RootStack = {
  Welcome: undefined;
  Permissions: undefined;
  // Onboarding pairing has its own name, so pairing swaps straight to Main instead of keeping this screen.
  FirstPair: undefined;
  Pair: undefined;
  Main: undefined;
  Devices: undefined;
};

export type Tabs = {Home: undefined; Clips: undefined; History: undefined; Settings: undefined};

export type RootProps<T extends keyof RootStack> = NativeStackScreenProps<RootStack, T>;
