'use client';

import { useMemo, useState, type ReactNode } from 'react';
import { useLocale, useTranslations } from 'next-intl';
import { Package, SearchX } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { usePendingRestarts, usePlugins } from '@/lib/api/hooks';
import { useAdminBase } from '@/lib/location';
import { useWideDesktop } from '@/lib/media';
import { goToQueryUrl } from '@/lib/query';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { filterPlugins, usePluginFilters } from '@/hooks/use-plugin-filters';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PluginLifecycleConfirm, type PluginDestructiveAction } from '@/components/plugins/PluginLifecycleConfirm';
import { type PluginRowAction } from '@/components/plugins/PluginRowActions';
import { PluginsToolbar } from '@/components/plugins/list/PluginsToolbar';
import { PluginsTable } from '@/components/plugins/list/PluginsTable';
import { PluginsMobileList } from '@/components/plugins/list/PluginsMobileList';
import type { PluginRow } from '@/lib/api/schemas';

/** 插件列表属性 */
export interface PluginsListPanelProps {
  /** 打开插件详情 */
  onSelect: (pluginId: string) => void;
  /** 展示形态 */
  variant?: 'page' | 'panel';
  /** 当前选中插件的标识 */
  selectedId?: string | null;
  /** 工具栏末尾动作 */
  action?: ReactNode;
}

/** 行内动作的待确认状态 */
interface PendingRowAction {
  /** 目标插件行 */
  plugin: PluginRow;
  /** 待确认的破坏性动作 */
  action: PluginDestructiveAction;
}

/** 插件列表 */
export function PluginsListPanel({ onSelect, variant = 'page', selectedId = null, action }: PluginsListPanelProps) {
  const t = useTranslations('plugins');
  const locale = useLocale();
  const base = useAdminBase(locale);
  const plugins = usePlugins();
  const pendingRestarts = usePendingRestarts();
  const pendingRestartIds = useMemo(
    () => new Set((pendingRestarts.data ?? []).map((entry) => entry.pluginId)),
    [pendingRestarts.data],
  );
  const filtersApi = usePluginFilters();
  const wide = useWideDesktop();
  const isPanel = variant === 'panel';
  const showTable = wide && !isPanel;
  const { startLifecycle } = useTaskActions();
  const [pending, setPending] = useState<PendingRowAction | null>(null);

  const filtered = useMemo(
    () => filterPlugins(plugins.data?.items ?? [], filtersApi.filters),
    [plugins.data?.items, filtersApi.filters],
  );

  const empty =
    plugins.data?.items.length === 0 ? (
      <EmptyState
        title={t('noPlugins')}
        description={t('noPluginsDescription')}
        icon={<Icon icon={Package} size="lg" color="secondary" />}
        isCompact
      />
    ) : (
      <EmptyState
        title={t('noMatches')}
        description={t('noMatchesDescription')}
        icon={<Icon icon={SearchX} size="lg" color="secondary" />}
        isCompact
      />
    );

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
        action={action}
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
          <PluginsTable
            rows={filtered}
            onSelect={onSelect}
            onRowAction={handleRowAction}
            pendingRestartIds={pendingRestartIds}
            empty={empty}
          />
        ) : (
          <PluginsMobileList
            rows={filtered}
            onSelect={onSelect}
            onRowAction={handleRowAction}
            selectedId={selectedId}
            pendingRestartIds={pendingRestartIds}
          />
        )}
      </AsyncSection>

      <PluginLifecycleConfirm
        plugin={pending === null ? null : pending.plugin}
        dependents={pending?.plugin.dependents}
        systemDependents={(pending?.plugin.dependents ?? []).filter(
          (dependent) => plugins.data?.items.find((item) => item.pluginId === dependent)?.system === true,
        )}
        action={pending?.action ?? null}
        onClose={() => setPending(null)}
      />
    </VStack>
  );
}
