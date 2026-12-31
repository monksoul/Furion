'use client';

import { useEffect, useState } from 'react';
import { useLocale } from 'next-intl';
import { Section } from '@astryxdesign/core/Section';
import { VStack } from '@astryxdesign/core/VStack';
import { useFeedSearch, useFeedSources } from '@/lib/api/hooks';
import { writeQuery } from '@/lib/query';
import { feedActionKey, type FeedVersionActionPlan } from '@/lib/plugins/feed-package-actions';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import type { FeedPackage } from '@/lib/api/schemas';
import { usePreferences } from '@/stores/preferences';
import { useSession } from '@/stores/session';
import { isActiveStatus, useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { FeedPackageConfirmDialog, type FeedPendingAction } from '@/components/plugins/FeedPackageConfirmDialog';
import { FeedPackageDetailDialog } from '@/components/plugins/FeedPackageDetailDialog';
import { FeedSourceManagerDialog } from '@/components/plugins/FeedSourceManagerDialog';
import { FeedSourcesPanel } from '@/components/plugins/FeedSourcesPanel';
import { TaskInlinePanel } from '@/components/plugins/TaskInlinePanel';

/** 源面板当前对话框 */
type FeedDialog =
  { kind: 'manager' } | { kind: 'detail'; key: string } | { kind: 'confirm'; action: FeedPendingAction } | null;

/** 插件包源面板 */
export function FeedSourcesView() {
  const locale = useLocale();
  const actions = useTaskActions();
  const tasks = useTasks((state) => state.tasks);
  const trayOpen = useUi((state) => state.taskTrayOpen);
  const account = useSession((state) => state.account);
  const allowUnsigned = usePreferences((state) => state.feedAllowUnsigned);
  const confirmSystem = usePreferences((state) => state.feedConfirmSystem);
  const canManage = account?.capabilities.pluginsManage === true;
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canUpgrade = account?.capabilities.pluginsUpgrade === true;
  const canTrust = canManage || account?.capabilities.pluginsTrust === true;
  const sources = useFeedSources();
  const [dialog, setDialog] = useState<FeedDialog>(null);
  const [activeTaskId, setActiveTaskId] = useState<string | null>(null);
  const [query, setQuery] = useState('');
  const [sourceFilter, setSourceFilter] = useState('');
  const activeTask = activeTaskId === null ? null : (tasks.find((task) => task.id === activeTaskId) ?? null);
  const busyKey =
    activeTask !== null && activeTask.feed != null && isActiveStatus(activeTask.status)
      ? feedActionKey(activeTask.feed.sourceId, activeTask.feed.pluginId, activeTask.feed.version)
      : null;
  const showsInlineTask = activeTask !== null && !trayOpen;
  const sourceRows = sources.data ?? [];
  const enabledSources = sourceRows.filter((source) => source.enabled);
  const activeSourceId = enabledSources.some((source) => source.id === sourceFilter) ? sourceFilter : null;
  const packages = useFeedSearch(query, activeSourceId, enabledSources.length > 0);
  const detailItem =
    dialog?.kind === 'detail'
      ? (packages.data?.find((item) => item.sourceId + ':' + item.pluginId === dialog.key) ?? null)
      : null;

  useEffect(() => {
    if (sourceFilter.length === 0 || sources.data === undefined) return;
    if (!sources.data.some((source) => source.id === sourceFilter && source.enabled)) {
      setSourceFilter('');
    }
  }, [sourceFilter, sources.data]);

  useEffect(() => {
    if (dialog?.kind !== 'detail' || packages.data === undefined) return;
    if (!packages.data.some((item) => item.sourceId + ':' + item.pluginId === dialog.key)) setDialog(null);
  }, [dialog, packages.data]);

  useEffect(() => {
    if (activeTask === null || activeTask.feed == null) return;
    const settledUpgrade =
      activeTask.status === 'success' ||
      activeTask.status === 'accepted' ||
      activeTask.status === 'pending' ||
      activeTask.status === 'blocked';
    const goDetail = activeTask.kind === 'upgrade' ? settledUpgrade : activeTask.status === 'success';
    if (!goDetail) return;
    const feed = activeTask.feed;
    const lastPlugin =
      activeTask.resultPlugins.length > 0 ? activeTask.resultPlugins[activeTask.resultPlugins.length - 1] : null;
    const detailId =
      activeTask.kind === 'upgrade'
        ? (activeTask.targetId ?? feed.pluginId)
        : (lastPlugin ?? activeTask.targetId ?? feed.pluginId);
    setActiveTaskId(null);
    setDialog(null);
    writeQuery((next) => {
      next.set('view', 'detail');
      next.set('id', detailId);
      next.delete('action');
      next.delete('page');
    }, 'push');
  }, [activeTask]);

  const refreshAll = (): void => {
    void Promise.all([sources.mutate(), packages.mutate()]);
  };

  const startAction = (target: FeedPackage, version: string, plan: FeedVersionActionPlan): void => {
    setDialog({ kind: 'confirm', action: { target, version, plan } });
  };

  const confirmPendingAction = (): void => {
    if (dialog?.kind !== 'confirm') return;
    const current = dialog.action;
    setDialog(null);
    const taskId = actions.startFeedPackage(
      current.plan.mode,
      {
        sourceId: current.target.sourceId,
        pluginId: current.target.pluginId,
        version: current.version,
        label: current.target.name,
        versionBefore: current.target.installedVersion,
      },
      {
        allowUnsigned: canTrust && allowUnsigned,
        confirmSystem: canTrust && confirmSystem,
        allowDowngrade: current.plan.mode === 'upgrade' ? current.plan.allowDowngrade : undefined,
      },
    );
    setActiveTaskId(taskId);
  };

  return (
    <VStack gap={0} width="100%">
      <FeedSourcesPanel
        sources={{
          rows: sourceRows,
          enabled: enabledSources,
          isLoading: sources.isLoading,
          isValidating: sources.isValidating,
          error: sources.error,
          hasData: sources.data !== undefined,
          onRetry: () => void sources.mutate(),
        }}
        packages={{
          rows: packages.data ?? [],
          isLoading: packages.isLoading,
          isValidating: packages.isValidating,
          error: packages.error,
          hasData: packages.data !== undefined,
          onRetry: () => void packages.mutate(),
        }}
        permissions={{ canManage, canInstall, canUpgrade, canTrust }}
        filters={{
          query,
          activeSourceId,
          onQueryChange: setQuery,
          onSourceChange: setSourceFilter,
        }}
        actions={{
          onRefreshAll: refreshAll,
          onManage: () => setDialog({ kind: 'manager' }),
          onSelect: (item) => setDialog({ kind: 'detail', key: item.sourceId + ':' + item.pluginId }),
          onAction: startAction,
          busyKey,
        }}
      />
      {showsInlineTask && activeTask !== null ? (
        <Section variant="transparent" padding={4}>
          <TaskInlinePanel taskId={activeTask.id} locale={locale} />
        </Section>
      ) : null}
      <FeedSourceManagerDialog
        isOpen={dialog?.kind === 'manager'}
        sources={sourceRows}
        canManage={canManage}
        onOpenChange={(open) => setDialog(open ? { kind: 'manager' } : null)}
        onChanged={async () => {
          await Promise.all([sources.mutate(), packages.mutate()]);
        }}
      />
      <FeedPackageDetailDialog
        item={detailItem}
        canInstall={canInstall}
        canUpgrade={canUpgrade}
        busyKey={busyKey}
        onOpenChange={(open) => {
          if (!open) setDialog(null);
        }}
        onAction={startAction}
      />
      <FeedPackageConfirmDialog
        pending={dialog?.kind === 'confirm' ? dialog.action : null}
        onOpenChange={(open) => {
          if (!open) setDialog(null);
        }}
        onConfirm={confirmPendingAction}
      />
    </VStack>
  );
}
