'use client';

import { TaskCard } from '@/components/common/tasks/TaskCard';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';

/** 页内任务状态属性。 */
interface TaskInlinePanelProps {
  /** 要展示的任务 ID；null 时不渲染。 */
  taskId: string | null;
  /** 当前语言。 */
  locale: string;
}

/**
 * 表单所启任务的页内状态
 *
 * 与任务托盘共用一张任务卡片。托盘打开时由托盘独占展示与操作，
 * 页内面板隐藏，同一任务只保留一套可点击动作。
 */
export function TaskInlinePanel({ taskId, locale }: TaskInlinePanelProps) {
  const trayOpen = useUi((state) => state.taskTrayOpen);
  const task = useTasks((state) => state.tasks.find((candidate) => candidate.id === taskId) ?? null);
  if (task === null || trayOpen) return null;
  return <TaskCard task={task} locale={locale} variant="inline" />;
}
