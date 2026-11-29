'use client';

import { useTranslations } from 'next-intl';
import {
  discoveryDeclarationKey,
  discoveryStatusKey,
  pluginSlotKey,
  pluginStateKey
} from '@/lib/enums';

/**
 * 后端枚举的本地化标签。
 *
 * 未知取值统一显示「未知」，不会把英文原名直接露给用户。
 */

/** 插件运行状态标签。 */
export function usePluginStateLabel(): (state: string) => string {
  const t = useTranslations('plugins');
  return (state: string) => t(pluginStateKey(state));
}

/** 挂载槽位标签。 */
export function usePluginSlotLabel(): (slot: string) => string {
  const t = useTranslations('plugins');
  return (slot: string) => t(pluginSlotKey(slot));
}

/** 发现状态标签。 */
export function useDiscoveryStatusLabel(): (status: string) => string {
  const t = useTranslations('observe');
  return (status: string) => t(discoveryStatusKey(status));
}

/** 发现声明方式标签。 */
export function useDiscoveryDeclarationLabel(): (kind: string) => string {
  const t = useTranslations('observe');
  return (kind: string) => t(discoveryDeclarationKey(kind));
}
