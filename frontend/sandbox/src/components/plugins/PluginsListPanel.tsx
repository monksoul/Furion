'use client';

import { useMemo, useState } from 'react';
import { useLocale, useTranslations } from 'next-intl';
import { Package, SearchX } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { usePlugins } from '@/lib/api/hooks';
import { useAdminBase } from '@/lib/location';
import { useDesktop } from '@/lib/media';
import { goToQueryUrl } from '@/lib/query';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { filterPlugins, usePluginFilters } from '@/hooks/use-plugin-filters';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PluginLifecycleConfirm, type PluginDestructiveAction, type PluginRowAction } from '@/components/plugins/PluginRowActions';
import { PluginsToolbar } from '@/components/plugins/list/PluginsToolbar';
import { PluginsTable } from '@/components/plugins/list/PluginsTable';
import { PluginsMobileList } from '@/components/plugins/list/PluginsMobileList';
import type { PluginRow } from '@/lib/api/schemas';

/** 插件列表属性。 */
export interface PluginsListPanelProps {
  /** 打开插件详情。 */
  onSelect: (pluginId: string) => void;
  /** 展示形态：整页表格或双栏左栏列表，默认整页。 */
  variant?: 'page' | 'panel';
  /** 当前选中的插件标识，双栏左栏用于高亮。 */
  selectedId?: string | null;
}

/** 行内动作与确认框的编排状态。 */
interface PendingRowAction {
  /** 目标插件行。 */
  plugin: PluginRow;
  /** 待确认的破坏性动作。 */
  action: PluginDestructiveAction;
}

/**
 * 插件列表
 *
 * 整页形态上方是搜索与筛选工具栏，桌面端为表格、窄屏为列表；
 * 双栏左栏形态固定为精简列表，行高亮由调用方给出。
 * 行内动作与详情页共用同一份动作可用性判定；启用直接进入任务，升级打开升级任务，
 * 禁用、重载与卸载在列表外统一弹一个确认框，执行复用生命周期任务。
 * 页头与滚动由外层负责，这里不创建第二个滚动区。
 *
 * @param props.onSelect 打开插件详情
 * @param props.variant 展示形态，默认整页
 * @param props.selectedId 当前选中项，默认无
 */
export function PluginsListPanel({ onSelect, variant = 'page', selectedId = null }: PluginsListPanelProps) {
  const t = useTranslations('plugins');
  const locale = useLocale();
  const base = useAdminBase(locale);
  const plugins = usePlugins();
  const filtersApi = usePluginFilters();
  const desktop = useDesktop();
  const { startLifecycle } = useTaskActions();
  const [pending, setPending] = useState<PendingRowAction | null>(null);
  const isPanel = variant === 'panel';
  const showTable = desktop && !isPanel;

  const filtered = useMemo(
    () => filterPlugins(plugins.data?.items ?? [], filtersApi.filters),
    [plugins.data?.items, filtersApi.filters]
  );

  const empty = plugins.data?.items.length === 0 ? (
    <EmptyState title={t('noPlugins')} description={t('noPluginsDescription')} icon={<Icon icon={Package} size="lg" color="secondary" />} isCompact />
  ) : (
    <EmptyState title={t('noMatches')} description={t('noMatchesDescription')} icon={<Icon icon={SearchX} size="lg" color="secondary" />} isCompact />
  );

  /**
   * 分发一行内的动作。
   *
   * 查看详情与升级是导航；启用直接进入生命周期任务；破坏性动作先收集、
   * 由列表根部的确认框统一承接，确认框不会挂在可点击列表行内部。
   */
  const handleRowAction = (plugin: PluginRow, action: PluginRowAction): void => {
    if (action === 'view') {
      onSelect(plugin.pluginId);
      return;
    }
    if (action === 'enable') {
      void startLifecycle('enable', { pluginId: plugin.pluginId, name: plugin.name, system: plugin.system }, false);
      return;
    }
    if (action === 'upgrade') {
      goToQueryUrl(consoleHref(base, locale, 'plugins?view=upgrade&id=' + encodeURIComponent(plugin.pluginId)));
      return;
    }
    setPending({ plugin, action });
  };

  return (
    <VStack gap={3} width="100%">
      <PluginsToolbar
        filters={filtersApi}
        count={plugins.data !== undefined ? filtered.length : null}
        showTable={showTable}
        desktop={desktop}
      />

      <AsyncSection
        isLoading={plugins.isLoading}
        isValidating={plugins.isValidating}
        error={plugins.error}
        hasData={plugins.data !== undefined}
        isEmpty={filtered.length === 0}
        onRetry={() => void plugins.mutate()}
        skeleton={<LoadingSection rows={6} compact />}
        empty={empty}
      >
        {showTable ? (
          <PluginsTable rows={filtered} onRowAction={handleRowAction} empty={empty} />
        ) : (
          <PluginsMobileList rows={filtered} onSelect={onSelect} onRowAction={handleRowAction} selectedId={selectedId} />
        )}
      </AsyncSection>

      <PluginLifecycleConfirm
        plugin={pending === null ? null : pending.plugin}
        action={pending?.action ?? null}
        onClose={() => setPending(null)}
      />
    </VStack>
  );
}
