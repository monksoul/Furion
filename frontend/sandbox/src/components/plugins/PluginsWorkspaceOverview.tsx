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

/** 插件工作区概览属性。 */
export interface PluginsWorkspaceOverviewProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 未选择插件时的插件工作区概览
 *
 * 汇总插件计数与待处理事项，作为右侧工作区的默认内容；
 * 待处理计数与顶栏、总览、待处理抽屉共用同一个 hook，同一时刻只给出一个数字。
 * 台账为空只表示没有当前记录，不表示历史清理已完成。
 */
export function PluginsWorkspaceOverview({ locale }: PluginsWorkspaceOverviewProps) {
  const account = useSession((state) => state.account);
  const canView = account?.capabilities.pluginsView === true;
  const canHealth = account?.capabilities.healthView === true;
  const plugins = usePlugins();
  const attention = useAttention({ plugins: canView, health: canHealth });
  const rows = plugins.data?.items ?? [];

  return (
    <VStack gap={4} width="100%">
      <PluginCountsCard plugins={plugins} rows={rows} />
      <PluginAttentionCard attention={attention} locale={locale} />
      <PluginQuickActionsCard locale={locale} />
    </VStack>
  );
}
