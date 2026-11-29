'use client';

import { useState, type ReactNode } from 'react';
import dynamic from 'next/dynamic';
import { useTranslations } from 'next-intl';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { useUi } from '@/stores/ui';
import { useSession } from '@/stores/session';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';

const PluginHealthDialog = dynamic(
  () => import('@/components/plugins/PluginHealthDialog').then((module) => module.PluginHealthDialog),
  { ssr: false }
);
const ResidueDiagnosticsDialog = dynamic(
  () => import('@/components/plugins/ResidueDiagnosticsDialog').then((module) => module.ResidueDiagnosticsDialog),
  { ssr: false }
);

/** 待处理表面（总览队列 / 待处理抽屉 / 插件待处理页）共享的动作与弹层。 */
export interface AttentionOverlays {
  /** 当前账号能否重启宿主；无权限时所有重启入口都不渲染。 */
  canRestart: boolean;
  /** 打开插件健康详情对话框。 */
  openHealth: (pluginId: string) => void;
  /** 打开插件残留诊断对话框。 */
  openResidue: (pluginId: string) => void;
  /** 打开重启确认框（确认后直接执行受管重启，不离开当前页）。 */
  requestRestart: () => void;
  /** 挂到当前页面的弹层集合。 */
  overlays: ReactNode;
}

/**
 * 待处理动作的统一编排
 *
 * 三个待处理表面共用同一份对话框与重启流程。诊断类动作只打开弹层、
 * 不跳转页面；重启走确认框与任务托盘，当前页数据由 SWR 刷新。
 */
export function useAttentionOverlays(locale: string): AttentionOverlays {
  const t = useTranslations('runtime');
  const account = useSession((state) => state.account);
  const actions = useTaskActions();
  const setTaskTrayOpen = useUi((state) => state.setTaskTrayOpen);
  const [healthId, setHealthId] = useState<string | null>(null);
  const [residueId, setResidueId] = useState<string | null>(null);
  const [restartOpen, setRestartOpen] = useState(false);
  const canRestart = account?.capabilities.hostRestart === true;

  const confirmRestart = (): void => {
    setRestartOpen(false);
    void actions.startRestart();
    setTaskTrayOpen(true);
  };

  const overlays = (
    <>
      {healthId !== null ? (
        <PluginHealthDialog
          pluginId={healthId}
          locale={locale}
          onOpenChange={(open) => { if (!open) setHealthId(null); }}
        />
      ) : null}
      {residueId !== null ? (
        <ResidueDiagnosticsDialog
          pluginId={residueId}
          canRestart={canRestart}
          onOpenChange={(open) => { if (!open) setResidueId(null); }}
          onRequestRestart={() => {
            setResidueId(null);
            setRestartOpen(true);
          }}
        />
      ) : null}
      {canRestart ? (
        <ConfirmDialog
          isOpen={restartOpen}
          onOpenChange={setRestartOpen}
          title={t('restartTitle')}
          description={t('restartDescription')}
          actionLabel={t('restartConfirm')}
          onAction={confirmRestart}
          tone="danger"
        />
      ) : null}
    </>
  );

  return {
    canRestart,
    openHealth: (pluginId: string) => setHealthId(pluginId),
    openResidue: (pluginId: string) => setResidueId(pluginId),
    requestRestart: () => setRestartOpen(true),
    overlays
  };
}
