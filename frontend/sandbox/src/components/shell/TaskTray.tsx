'use client';

import { useEffect } from 'react';
import { useTranslations } from 'next-intl';
import { ListTodo, Trash2 } from 'lucide-react';
import { Drawer, DrawerHeader } from '@astryxdesign/core/Drawer';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Text } from '@astryxdesign/core/Text';
import { TaskCard } from '@/components/common/tasks/TaskCard';
import { activeTaskCount, isActiveStatus, isOpenStatus, useTasks, type TaskRecord } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { reconcileOpenTasks } from '@/features/tasks/task-reconciliation';
import type { AppLocale } from '@/lib/constants';

/** 任务托盘属性。 */
interface TaskTrayProps {
  /** 当前语言。 */
  locale: AppLocale;
}

/**
 * 托盘内是否提供取消。
 *
 * 上传任务持有中止控制器时 canCancel 为真；重启任务在运行或等待恢复期间
 * 也有控制器，这两类之外的操作已经发给宿主，不提供取消按钮。
 *
 * @param task 任务记录
 * @returns 可以取消时为 true
 */
function isCancelable(task: TaskRecord): boolean {
  if (task.canCancel) return true;
  return task.kind === 'restart' && isActiveStatus(task.status);
}

/**
 * 任务托盘
 *
 * 列出进行中与已结束的任务并显示任务计数；关闭托盘不会取消任务。
 * 只有上传与重启任务会得到取消按钮，失败任务带可复制的诊断信息。
 *
 * @param props.locale 当前语言
 */
export function TaskTray({ locale }: TaskTrayProps) {
  const t = useTranslations('task');
  const open = useUi((state) => state.taskTrayOpen);
  const setOpen = useUi((state) => state.setTaskTrayOpen);
  const tasks = useTasks((state) => state.tasks);
  const clearFinished = useTasks((state) => state.clearFinished);

  useEffect(() => {
    if (open) void reconcileOpenTasks();
  }, [open]);

  const activeCount = activeTaskCount(tasks);
  const finishedCount = tasks.filter((task) => !isOpenStatus(task.status)).length;
  const hasUncancellableActive = tasks.some((task) => isActiveStatus(task.status) && !isCancelable(task));

  return (
    <Drawer isOpen={open} onOpenChange={setOpen} label={t('title')}>
      <Layout
        header={
          <DrawerHeader
            title={t('title')}
            subtitle={tasks.length === 0 ? t('subtitle') : t('traySummary', { total: tasks.length, active: activeCount })}
            onOpenChange={setOpen}
          />
        }
        content={
          <LayoutContent>
            {tasks.length === 0 ? (
              <EmptyState title={t('empty')} description={t('emptyDescription')} icon={<Icon icon={ListTodo} size="lg" color="secondary" />} isCompact />
            ) : (
              <VStack gap={3}>
                {tasks.map((task) => (
                  <TaskCard
                    key={task.id}
                    task={isCancelable(task) === task.canCancel ? task : { ...task, canCancel: isCancelable(task) }}
                    locale={locale}
                    variant="tray"
                  />
                ))}
              </VStack>
            )}
          </LayoutContent>
        }
        footer={
          tasks.length === 0 ? undefined : (
            <LayoutFooter>
              <HStack width="100%" justify="between" vAlign="center" wrap="wrap" gap={2}>
                {hasUncancellableActive ? (
                  <Text type="supporting" color="secondary">{t('cancelHint')}</Text>
                ) : (
                  <Text type="supporting" color="secondary">{t('subtitle')}</Text>
                )}
                <Button
                  label={t('clearFinished')}
                  variant="ghost"
                  size="sm"
                  icon={<Icon icon={Trash2} size="sm" />}
                  isDisabled={finishedCount === 0}
                  onClick={clearFinished}
                />
              </HStack>
            </LayoutFooter>
          )
        }
      />
    </Drawer>
  );
}
