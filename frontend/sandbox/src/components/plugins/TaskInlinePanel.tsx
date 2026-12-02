'use client';

import { TaskCard } from '@/components/common/tasks/TaskCard';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';

/** 页内任务状态属性 */
interface TaskInlinePanelProps {
  /** 任务 ID，null 时不渲染 */
  taskId: string | null;
  /** 当前语言 */
  locale: string;
}

/** 页内任务卡，任务托盘打开时不显示 */
export function TaskInlinePanel({ taskId, locale }: TaskInlinePanelProps) {
  const trayOpen = useUi((state) => state.taskTrayOpen);
  const task = useTasks((state) => state.tasks.find((candidate) => candidate.id === taskId) ?? null);
  if (task === null || trayOpen) return null;
  return <TaskCard task={task} locale={locale} variant="inline" />;
}
