'use client';

import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import type { IdentityDenial, TrustDenial } from '@/lib/errors';
import type { OperationReceipt } from '@/lib/tasks/receipt';

/** 由任务托盘跟踪的长时运维动作。 */
export type TaskKind = 'install' | 'upgrade' | 'enable' | 'disable' | 'reload' | 'uninstall' | 'restart';

/**
 * 任务生命周期
 *
 * success 只用于证据充分的完成；pending 表示已落到待重启/待清理台账，
 * blocked 表示自动清理已放弃或需要人工处理；accepted 表示请求成功但结果无法确认。
 */
export type TaskStatus =
  | 'queued'
  | 'running'
  | 'waiting'
  | 'needs-trust'
  | 'needs-identity'
  | 'success'
  | 'pending'
  | 'blocked'
  | 'accepted'
  | 'error'
  | 'canceled'
  | 'interrupted';

/** 重试时保留的请求选项。 */
export interface TaskOptions {
  approve?: boolean;
  allowUnsigned?: boolean;
  overrideReservedIdentity?: boolean;
  confirmSystem?: boolean;
  removeData?: boolean;
  allowDowngrade?: boolean;
}

/** 附加到失败任务的诊断块。 */
export interface TaskError {
  status: number | null;
  code: string | null;
  traceId: string | null;
  message: string;
  messageKey?: string;
  /** 下一步建议的翻译键，与主文案一起展示。 */
  nextStepKey?: string;
}

/** 托盘中展示的一项任务。 */
export interface TaskRecord {
  id: string;
  kind: TaskKind;
  targetId: string | null;
  targetLabel: string;
  status: TaskStatus;
  stage: string;
  startedAt: number;
  finishedAt: number | null;
  error: TaskError | null;
  trust: TrustDenial | null;
  identity: IdentityDenial | null;
  resultPlugins: string[];
  resultState: string | null;
  /** 写操作完成后由回读得到的回执；进行中或重启任务为空。 */
  receipt: OperationReceipt | null;
  /** 升级前记录的版本，用于判断升级是否已生效。 */
  versionBefore: string | null;
  options: TaskOptions;
  file: File | null;
  canCancel: boolean;
}

interface TaskState {
  tasks: TaskRecord[];
  add: (task: TaskRecord) => void;
  patch: (id: string, patch: Partial<TaskRecord>) => void;
  remove: (id: string) => void;
  clearFinished: () => void;
  markInterrupted: () => void;
}

/** 托盘最多保留的任务条数。 */
const MAX_TASKS = 30;

/** 任务是否已到终态，终态任务不再需要上传的文件对象。 */
function isTerminal(status: TaskStatus): boolean {
  return status === 'success'
    || status === 'pending'
    || status === 'blocked'
    || status === 'accepted'
    || status === 'error'
    || status === 'canceled'
    || status === 'interrupted';
}

/** 任务是否仍在等待结果。 */
export function isActiveStatus(status: TaskStatus): boolean {
  return status === 'queued' || status === 'running' || status === 'waiting' || status === 'needs-trust' || status === 'needs-identity';
}

/** 任务是否需要运维者继续关注：进行中、待输入、待重启/待清理与清理受阻。 */
export function isOpenStatus(status: TaskStatus): boolean {
  return isActiveStatus(status) || status === 'pending' || status === 'blocked';
}

/**
 * 长时运维任务队列，任务托盘、页内面板与表单共用。
 *
 * 任务存在会话存储里，刷新后仍在；未跑完的任务由 `markInterrupted` 标记为中断。
 * 上传的文件对象只保留到任务结束，不写进存储，刷新后重试需要重新选择文件。
 */
export const useTasks = create<TaskState>()(
  persist(
    (set) => ({
      tasks: [],
      add: (task) => set((state) => ({ tasks: [task, ...state.tasks].slice(0, MAX_TASKS) })),
      patch: (id, patch) =>
        set((state) => ({
          tasks: state.tasks.map((task) => {
            if (task.id !== id) return task;
            const next = { ...task, ...patch };
            return patch.status !== undefined && isTerminal(patch.status) ? { ...next, file: null } : next;
          })
        })),
      remove: (id) => set((state) => ({ tasks: state.tasks.filter((task) => task.id !== id) })),
      clearFinished: () =>
        set((state) => ({
          tasks: state.tasks.filter((task) => isOpenStatus(task.status))
        })),
      markInterrupted: () =>
        set((state) => ({
          tasks: state.tasks.map((task) =>
            task.status === 'running' || task.status === 'queued' || task.status === 'waiting'              ? {
                  ...task,
                  status: 'interrupted',
                  stage: 'stage.interrupted',
                  finishedAt: Date.now(),
                  canCancel: false,
                  error: {
                    status: null,
                    code: 'console.task_interrupted',
                    traceId: null,
                    message: 'The page was reloaded before the task reported a result.',
                    messageKey: 'task.interrupted'
                  }
                }
              : task
          )
        }))
    }),
    {
      name: 'furion.sandbox.tasks',
      version: 1,
      storage: createJSONStorage(() => window.sessionStorage),
      skipHydration: true,
      partialize: (state) => ({
        tasks: state.tasks.map((task) => ({ ...task, file: null }))
      })
    }
  )
);

/** 仍需运维者关注的任务数。 */
export function activeTaskCount(tasks: TaskRecord[]): number {
  return tasks.filter((task) => isOpenStatus(task.status)).length;
}

/** 在不假设安全上下文的前提下创建任务标识。 */
export function newTaskId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return 'task-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 10);
}
