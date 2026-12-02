'use client';

import { VStack } from '@astryxdesign/core/VStack';
import { usePlugins } from '@/lib/api/hooks';
import { useAttention } from '@/hooks/use-attention';
import { useSession } from '@/stores/session';
import {
  PluginAttentionCard,
  PluginCountsCard,
  PluginQuickActionsCard
} from '@/components/plugins/plugins-workspace-cards';

/** 插件工作区概览属性 */
export interface PluginsWorkspaceOverviewProps {
  /** 当前语言 */
  locale: string;
}

/** 未选择插件时的插件工作区概览：计数、待处理与快捷入口 */
export function PluginsWorkspaceOverview({ locale }: PluginsWorkspaceOverviewProps) {
  const account = useSession((state) => state.account);
  const canView = account?.capabilities.pluginsView === true;
  const canHealth = account?.capabilities.healthView === true;
  const plugins = usePlugins();
  const attention = useAttention({ plugins: canView, health: canHealth });
  const rows = plugins.data?.items ?? [];

  return (
    <VStack gap={0} width="100%">
      <PluginCountsCard plugins={plugins} rows={rows} />
      <PluginAttentionCard attention={attention} locale={locale} />
      <PluginQuickActionsCard locale={locale} />
    </VStack>
  );
}
