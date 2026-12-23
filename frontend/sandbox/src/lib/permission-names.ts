import { SANDBOX_PERMISSIONS } from '@/lib/authz';

/** 权限码到控制台能力名的映射 */
const CAPABILITY_BY_CODE: ReadonlyMap<string, string> = new Map(
  Object.entries(SANDBOX_PERMISSIONS).map(([capability, code]) => [code, capability]),
);

/** 权限名文案的位置 */
export interface PermissionNameKey {
  /** 文案命名空间 */
  namespace: 'account' | 'access';
  /** 命名空间内的键 */
  key: string;
}

/** 权限码对应的文案位置，没有对应文案时返回空 */
export function permissionNameKey(code: string): PermissionNameKey | null {
  const capability = CAPABILITY_BY_CODE.get(code);
  if (capability !== undefined) return { namespace: 'account', key: 'cap_' + capability };
  return { namespace: 'access', key: 'permissionNames.' + code.replace(/[^A-Za-z0-9]/g, '_') };
}
