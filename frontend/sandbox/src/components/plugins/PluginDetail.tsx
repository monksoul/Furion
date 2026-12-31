'use client';

import { useEffect, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { MousePointerClick } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/VStack';
import { usePendingRestarts, usePluginDetail, usePlugins } from '@/lib/api/hooks';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { openApp as openAppWindow } from '@/lib/app-window';
import { useSession } from '@/stores/session';
import { isActiveStatus, useTasks } from '@/stores/tasks';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import {
  isDestructiveAction,
  PLUGIN_ACTIONS,
  resolvePluginActions,
  type PluginActionMatrix,
} from '@/lib/plugin-actions';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PluginActions } from '@/components/plugins/detail/PluginActions';
import { PluginAboutCard } from '@/components/plugins/detail/PluginAboutCard';
import { PluginDependenciesCard } from '@/components/plugins/detail/PluginDependenciesCard';
import { PluginDeploymentCard } from '@/components/plugins/detail/PluginDeploymentCard';
import { PluginDetailHeader } from '@/components/plugins/detail/PluginDetailHeader';
import { PluginLastReceipt } from '@/components/plugins/detail/PluginLastReceipt';
import { PluginOperationStatus } from '@/components/plugins/PluginOperationStatus';
import { PluginProcessCard } from '@/components/plugins/detail/PluginProcessCard';
import { PluginRuntimeStrip } from '@/components/plugins/detail/PluginRuntimeStrip';
import { PluginEndpointsCard } from '@/components/plugins/detail/PluginEndpointsCard';
import { PluginSignatureCard } from '@/components/plugins/detail/PluginSignatureCard';
import { PluginHealthPanel } from '@/components/plugins/PluginHealthPanel';
import { PluginConfigurationDialog } from '@/components/plugins/PluginConfigurationDialog';
import { PluginDocumentsPanel } from '@/components/plugins/PluginDocumentsPanel';
import { PluginManifestDialog } from '@/components/plugins/PluginManifestDialog';
import type { PluginDestructiveAction } from '@/components/plugins/PluginLifecycleConfirm';
import { readsHostConfiguration, type PluginDetail as PluginDetailModel } from '@/lib/api/schemas';

/** 插件详情属性 */
export interface PluginDetailProps {
  /** 插件 ID */
  pluginId: string;
  /** 当前语言 */
  locale: string;
  /** URL 带来的一次性动作 */
  action: string | null;
  /** 一次性动作处理后的回调 */
  onActionHandled: () => void;
  /** 返回插件列表 */
  onBack: () => void;
}

/** URL 一次性动作的取值集合 */
const URL_ACTIONS: readonly string[] = ['enable', ...PLUGIN_ACTIONS];

/** 插件详情 */
export function PluginDetail({ pluginId, locale, action, onActionHandled, onBack }: PluginDetailProps) {
  const t = useTranslations('plugins');
  const account = useSession((state) => state.account);
  const detail = usePluginDetail(pluginId);
  const plugins = usePlugins();
  const { apps } = usePluginApps(true);
  const base = useAdminBase(locale);
  const tasks = useTasks((state) => state.tasks);
  const { startLifecycle } = useTaskActions();
  const [pending, setPending] = useState<PluginDestructiveAction | null>(null);
  const [configurationOpen, setConfigurationOpen] = useState(false);
  const [manifestOpen, setManifestOpen] = useState(false);
  const handledActionRef = useRef<string | null>(null);

  const plugin: PluginDetailModel | undefined = detail.data;
  const publicPath = plugins.data?.items.find((item) => item.pluginId === pluginId)?.publicPath ?? null;
  const app = apps.find((candidate) => candidate.pluginId === pluginId);
  const capabilities = account?.capabilities ?? null;
  const canHealth = capabilities?.healthView === true;
  const canConfigure = capabilities?.settingsView === true && readsHostConfiguration(plugin?.deployment.shape);
  const canTrustSystem = capabilities?.pluginsTrust === true || capabilities?.pluginsManage === true;
  const busy = tasks.some((task) => task.targetId === pluginId && isActiveStatus(task.status));
  const { data: restarts } = usePendingRestarts();
  const pendingRestart = (restarts ?? []).some((entry) => entry.pluginId === pluginId);
  const matrix: PluginActionMatrix | null =
    plugin === undefined
      ? null
      : resolvePluginActions({
          state: plugin.identity.state,
          source: plugin.identity.source,
          system: plugin.deployment.system,
          capabilities,
          isBusy: busy,
          dependents: plugin.dependents ?? [],
          pendingRestart,
        });

  useEffect(() => {
    if (action === null) {
      handledActionRef.current = null;
      return;
    }
    if (plugin === undefined || matrix === null) return;
    if (!URL_ACTIONS.includes(action)) {
      onActionHandled();
      return;
    }
    const key = pluginId + ':' + action;
    if (handledActionRef.current === key) return;
    handledActionRef.current = key;
    const target = { pluginId: plugin.identity.pluginId, name: plugin.identity.name, system: plugin.deployment.system };
    if (action === 'enable') {
      if (matrix.enable.status === 'available') void startLifecycle('enable', target, false);
      onActionHandled();
      return;
    }
    if (action === 'upgrade') {
      if (matrix.upgrade.status === 'available') {
        goToQueryUrl(consoleHref(base, locale, 'plugins?view=upgrade&id=' + encodeURIComponent(pluginId)));
      }
      onActionHandled();
      return;
    }
    const destructive = action as PluginDestructiveAction;
    if (isDestructiveAction(destructive) && matrix[destructive].status === 'available') setPending(destructive);
    onActionHandled();
  }, [action, base, locale, matrix, onActionHandled, plugin, pluginId, startLifecycle]);

  if (detail.isLoading && plugin === undefined) return <LoadingSection rows={8} />;
  if (detail.error !== undefined && plugin === undefined) {
    if (detail.error.isNotFound) {
      return (
        <EmptyState
          title={t('notFoundTitle')}
          description={t('notFoundDescription')}
          icon={<Icon icon={MousePointerClick} size="lg" color="secondary" />}
          isCompact
          actions={<Button label={t('backToList')} variant="secondary" onClick={onBack} />}
        />
      );
    }
    return <ErrorState error={detail.error} onRetry={() => void detail.mutate()} />;
  }
  if (plugin === undefined || matrix === null) return null;

  const state = plugin.identity.state;
  const systemBlocked = plugin.deployment.system && !canTrustSystem;
  const canReEnable = matrix.enable.status === 'available';

  return (
    <VStack gap={0} width="100%">
      <PluginDetailHeader
        plugin={plugin}
        publicPath={publicPath}
        showsSystemTrustWarning={systemBlocked}
        canReEnable={canReEnable}
        onReEnable={() =>
          void startLifecycle(
            'enable',
            { pluginId: plugin.identity.pluginId, name: plugin.identity.name, system: plugin.deployment.system },
            false,
          )
        }
        onBack={onBack}
        actions={
          <PluginActions
            plugin={plugin}
            matrix={matrix}
            locale={locale}
            pending={pending}
            onPendingChange={setPending}
            systemDependents={(plugin.dependents ?? []).filter(
              (dependent) => plugins.data?.items.find((item) => item.pluginId === dependent)?.system === true,
            )}
            onOpenApp={
              app === undefined
                ? null
                : () =>
                    openAppWindow(app, () =>
                      goToQueryUrl(consoleHref(base, locale, 'apps?app=' + encodeURIComponent(app.pluginId))),
                    )
            }
            onConfigure={canConfigure ? () => setConfigurationOpen(true) : null}
            onViewManifest={() => setManifestOpen(true)}
          />
        }
      />

      <PluginOperationStatus pluginId={pluginId} />

      <PluginRuntimeStrip pluginId={pluginId} state={state} locale={locale} />

      <PluginLastReceipt pluginId={pluginId} locale={locale} />

      <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={0}>
        <PluginAboutCard about={plugin.about} />
        <PluginDeploymentCard deployment={plugin.deployment} />
        <PluginDependenciesCard
          dependencies={plugin.dependencies}
          dependents={plugin.dependents ?? []}
          nugetPackages={plugin.nugetPackages}
        />
        <PluginSignatureCard signature={plugin.signature} licensing={plugin.licensing} locale={locale} />
      </Grid>

      <PluginEndpointsCard endpoints={plugin.endpoints} />
      {plugin.deployment.hasProcess ? (
        <PluginProcessCard pluginId={pluginId} isRunning={state === 'enabled'} locale={locale} />
      ) : null}
      <PluginDocumentsPanel documents={plugin.documents} />
      {canHealth ? <PluginHealthPanel pluginId={pluginId} locale={locale} isRunning={state === 'enabled'} /> : null}
      <PluginConfigurationDialog pluginId={configurationOpen ? pluginId : null} onOpenChange={setConfigurationOpen} />
      <PluginManifestDialog pluginId={manifestOpen ? pluginId : null} onOpenChange={setManifestOpen} />
    </VStack>
  );
}
