'use client';

import { useTranslations } from 'next-intl';
import {
  discoveryDeclarationKey,
  discoveryStatusKey,
  pluginSlotKey,
  pluginStateKey
} from '@/lib/enums';

/** 插件运行状态标签 */
export function usePluginStateLabel(): (state: string) => string {
  const t = useTranslations('plugins');
  return (state: string) => t(pluginStateKey(state));
}

/** 挂载槽位标签 */
export function usePluginSlotLabel(): (slot: string) => string {
  const t = useTranslations('plugins');
  return (slot: string) => t(pluginSlotKey(slot));
}

/** 发现状态标签 */
export function useDiscoveryStatusLabel(): (status: string) => string {
  const t = useTranslations('observe');
  return (status: string) => t(discoveryStatusKey(status));
}

/** 发现声明方式标签 */
export function useDiscoveryDeclarationLabel(): (kind: string) => string {
  const t = useTranslations('observe');
  return (kind: string) => t(discoveryDeclarationKey(kind));
}
