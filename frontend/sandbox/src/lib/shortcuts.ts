import type { Capabilities } from '@/lib/api/schemas';
import type { Capability } from '@/lib/authz';
import type { Workspace } from '@/lib/constants';

/** 快速跳转快捷键 */
export interface NavigationShortcut {
  /** 快捷键文案键 */
  key: string;
  /** G 之后按下的字母 */
  letter: string;
  /** 目标工作区 */
  workspace: Workspace;
  /** 需要的权限，任一满足即可，空数组不限制 */
  capabilities: readonly Capability[];
}

/** 快速跳转快捷键清单 */
export const NAVIGATION_SHORTCUTS: readonly NavigationShortcut[] = [
  { key: 'overview', letter: 'o', workspace: 'overview', capabilities: [] },
  { key: 'plugins', letter: 'p', workspace: 'plugins', capabilities: ['pluginsView'] },
  { key: 'runtime', letter: 'r', workspace: 'runtime', capabilities: ['settingsView', 'hostRestart', 'hostView'] },
  { key: 'observe', letter: 'e', workspace: 'observe', capabilities: ['observabilityView'] },
  { key: 'apps', letter: 'a', workspace: 'apps', capabilities: ['pluginsView'] },
  { key: 'access', letter: 'c', workspace: 'access', capabilities: ['accessView', 'auditsView'] },
  { key: 'account', letter: 'u', workspace: 'account', capabilities: [] },
  { key: 'about', letter: 'i', workspace: 'about', capabilities: [] },
];

/** 判断账号是否满足快捷键所需权限 */
export function allowsNavigationShortcut(
  capabilities: Capabilities | null | undefined,
  shortcut: NavigationShortcut,
): boolean {
  if (shortcut.capabilities.length === 0) return true;
  return shortcut.capabilities.some((capability) => capabilities?.[capability] === true);
}
