import {PermissionsAndroid, Platform, type Permission} from 'react-native';

// Android 17 (API 37) runtime permission for LAN access (SPEC section 11).
const LOCAL_NETWORK = 'android.permission.ACCESS_LOCAL_NETWORK' as Permission;

export type PermKind = 'localNetwork' | 'notifications';
export type PermState = 'granted' | 'denied' | 'blocked' | 'notNeeded';

function permission(kind: PermKind): Permission | null {
  const api = Platform.Version as number;
  if (kind === 'localNetwork') return api >= 37 ? LOCAL_NETWORK : null;
  return api >= 33 ? PermissionsAndroid.PERMISSIONS.POST_NOTIFICATIONS : null;
}

export async function checkPermission(kind: PermKind): Promise<PermState> {
  const p = permission(kind);
  if (!p) return 'notNeeded';
  return (await PermissionsAndroid.check(p)) ? 'granted' : 'denied';
}

export async function requestPermission(kind: PermKind): Promise<PermState> {
  const p = permission(kind);
  if (!p) return 'notNeeded';
  const r = await PermissionsAndroid.request(p);
  return r === 'granted' ? 'granted' : r === 'never_ask_again' ? 'blocked' : 'denied';
}
