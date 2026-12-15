'use client';

import { Card } from '@astryxdesign/core/Card';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { useTasks, type TaskRecord } from '@/stores/tasks';
import { useSession } from '@/stores/session';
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
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const actions = useTaskActions();
  const remove = useTasks((state) => state.remove);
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
  const canTrust = account?.capabilities.pluginsTrust === true || account?.capabilities.pluginsManage === true;
  const targetGone =
    task.kind === 'uninstall' &&
    (task.status === 'success' || task.status === 'pending' || task.status === 'blocked' || task.status === 'accepted');
  const reselectFile = task.file === null && (task.status === 'needs-trust' || task.status === 'needs-identity');
  const uninstallingAccepted = task.resultState === 'uninstalling' && task.status !== 'success';
  const goRestart = (): void => goToQueryUrl(consoleHref(base, locale, 'runtime?view=host&action=restart'));

  return (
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
          finished={finished}
          targetGone={targetGone}
          onRemove={() => remove(task.id)}
          locale={locale}
        />
      </VStack>
    </Card>
  );
}
