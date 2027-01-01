'use client';

import { useState } from 'react';
import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { VStack } from '@astryxdesign/core/VStack';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { isConfirmationStatus, useTasks, type TaskRecord } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import {
  TaskCardActions,
  TaskCardHeader,
  TaskCardNotes,
  TaskCardOutcome,
} from '@/components/common/tasks/TaskCardSections';
import { TaskIdentitySection, TaskTrustSection } from '@/components/common/tasks/TaskCardPrompts';

/** 任务卡片排版变体 */
export type TaskCardVariant = 'tray' | 'inline';

/** 任务卡片属性 */
export interface TaskCardProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 当前语言 */
  locale: string;
  /** 排版变体 */
  variant: TaskCardVariant;
}

/** 任务卡片 */
export function TaskCard({ task, locale, variant }: TaskCardProps) {
  const runtimeT = useTranslations('runtime');
  const account = useSession((state) => state.account);
  const actions = useTaskActions();
  const setTaskTrayOpen = useUi((state) => state.setTaskTrayOpen);
  const remove = useTasks((state) => state.remove);
  const [restartOpen, setRestartOpen] = useState(false);
  const isTray = variant === 'tray';
  const finished =
    task.status === 'success' ||
    task.status === 'pending' ||
    task.status === 'blocked' ||
    task.status === 'accepted' ||
    task.status === 'error' ||
    task.status === 'canceled' ||
    task.status === 'interrupted';
  const canRestart = account?.capabilities.hostRestart === true;
  const canHealth = account?.capabilities.healthView === true;
  const canTrust = account?.capabilities.pluginsTrust === true || account?.capabilities.pluginsManage === true;
  const targetGone =
    task.kind === 'uninstall' &&
    (task.status === 'success' || task.status === 'pending' || task.status === 'blocked' || task.status === 'accepted');
  const confirmationPending = isConfirmationStatus(task.status);
  const packageFileLost =
    (task.kind === 'install' || task.kind === 'upgrade') && task.file === null && task.feed == null;
  const reselectFile =
    packageFileLost && (confirmationPending || task.status === 'error' || task.status === 'interrupted');
  const uninstallingAccepted = task.resultState === 'uninstalling' && task.status !== 'success';
  const goRestart = (): void => setRestartOpen(true);
  const confirmRestart = (): void => {
    setRestartOpen(false);
    void actions.startRestart();
    setTaskTrayOpen(true);
  };

  return (
    <>
      <Card padding={isTray ? 3 : 4}>
        <VStack gap={2}>
          <TaskCardHeader task={task} isTray={isTray} locale={locale} />
          <TaskCardOutcome task={task} isTray={isTray} canRestart={canRestart} onRestart={goRestart} />
          <TaskCardNotes task={task} uninstallingAccepted={uninstallingAccepted} reselectFile={reselectFile} />
          <TaskTrustSection
            task={task}
            canTrust={canTrust}
            reselectFile={reselectFile}
            onRetry={() => actions.retryTrust(task.id)}
          />
          <TaskIdentitySection
            task={task}
            isTray={isTray}
            canTrust={canTrust}
            reselectFile={reselectFile}
            onRetry={() => actions.retryIdentity(task.id)}
          />
          <TaskCardActions
            task={task}
            isTray={isTray}
            canRemove={finished || confirmationPending}
            showInlineRemove={reselectFile}
            targetGone={targetGone}
            onRemove={() => remove(task.id)}
            locale={locale}
          />
        </VStack>
      </Card>
      {canRestart && restartOpen ? (
        <ConfirmDialog
          isOpen={restartOpen}
          onOpenChange={setRestartOpen}
          title={runtimeT('restartTitle')}
          description={
            canHealth
              ? runtimeT('restartDescription')
              : runtimeT('restartDescription') + ' ' + runtimeT('restartNoHealthNote')
          }
          actionLabel={runtimeT('restartConfirm')}
          onAction={confirmRestart}
          tone="danger"
        />
      ) : null}
    </>
  );
}
