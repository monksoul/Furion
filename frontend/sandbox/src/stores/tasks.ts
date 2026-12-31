'use client';

import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import type { IdentityDenial, TrustDenial } from '@/lib/errors';
import type { OperationReceipt } from '@/lib/tasks/receipt';

/** 由任务托盘跟踪的长时运维动作 */
export type TaskKind = 'install' | 'upgrade' | 'enable' | 'disable' | 'reload' | 'uninstall' | 'restart';

/** 任务状态 */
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

/** 重试时保留的请求选项 */
export interface TaskOptions {
  approve?: boolean;
  allowUnsigned?: boolean;
  overrideReservedIdentity?: boolean;
  confirmSystem?: boolean;
  removeData?: boolean;
  cascade?: boolean;
  allowDowngrade?: boolean;
}

/** 源里的插件包目标 */
export interface TaskFeedTarget {
  /** 源标识 */
  sourceId: string;
  /** 插件标识 */
  pluginId: string;
  /** 版本号 */
  version: string;
}

/** 附加到失败任务的诊断块 */
export interface TaskError {
  status: number | null;
  code: string | null;
  traceId: string | null;
  message: string;
  messageKey?: string;
  /** 下一步的翻译键 */
  nextStepKey?: string;
}

/** 托盘中展示的一项任务 */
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
  /** 写操作回读得到的回执 */
  receipt: OperationReceipt | null;
  /** 后台确认截止时刻 */
  followUpUntil?: number | null;
  /** 升级前的版本 */
  versionBefore: string | null;
  /** 重启前宿主实例标识 */
  instanceIdBefore?: string | null;
  /** 重启后宿主实例标识 */
  instanceIdAfter?: string | null;
  /** 重启后宿主启动时间 */
  hostStartedAtUtc?: string | null;
  options: TaskOptions;
  file: File | null;
  /** 从插件包源安装或升级时的目标，上传任务为空 */
  feed?: TaskFeedTarget | null;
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

/** 托盘最多保留的任务条数 */
const MAX_TASKS = 30;

/** 任务是否已到终态 */
function isTerminal(status: TaskStatus): boolean {
  return (
    status === 'success' ||
    status === 'pending' ||
    status === 'blocked' ||
    status === 'accepted' ||
    status === 'error' ||
    status === 'canceled' ||
    status === 'interrupted'
  );
}

/** 任务是否正在执行或等待宿主结果（等待用户确认不算进行中） */
export function isActiveStatus(status: TaskStatus): boolean {
  return status === 'queued' || status === 'running' || status === 'waiting';
}

/** 任务是否等待用户确认（批准受信作者或覆盖保留身份） */
export function isConfirmationStatus(status: TaskStatus): boolean {
  return status === 'needs-trust' || status === 'needs-identity';
}

/** 任务是否需要继续关注 */
export function isOpenStatus(status: TaskStatus): boolean {
  return isActiveStatus(status) || isConfirmationStatus(status) || status === 'pending' || status === 'blocked';
}

/** 长时运维任务队列 */
export const useTasks = create<TaskState>()(
  persist(
    (set) => ({
      tasks: [],
      add: (task) =>
        set((state) => ({
          tasks: [
            task,
            ...state.tasks.map((existing) =>
              task.targetId !== null &&
              existing.targetId === task.targetId &&
              existing.followUpUntil !== undefined &&
              existing.followUpUntil !== null
                ? { ...existing, followUpUntil: null }
                : existing,
            ),
          ].slice(0, MAX_TASKS),
        })),
      patch: (id, patch) =>
        set((state) => ({
          tasks: state.tasks.map((task) => {
            if (task.id !== id) return task;
            const next = { ...task, ...patch };
            return patch.status !== undefined && isTerminal(patch.status) ? { ...next, file: null } : next;
          }),
        })),
      remove: (id) => set((state) => ({ tasks: state.tasks.filter((task) => task.id !== id) })),
      clearFinished: () =>
        set((state) => ({
          tasks: state.tasks.filter((task) => isOpenStatus(task.status)),
        })),
      markInterrupted: () =>
        set((state) => ({
          tasks: state.tasks.map((task) =>
            task.status === 'running' || task.status === 'queued' || task.status === 'waiting'
              ? {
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
                    messageKey: 'task.interrupted',
                  },
                }
              : task,
          ),
        })),
    }),
    {
      name: 'furion.sandbox.tasks',
      version: 1,
      storage: createJSONStorage(() => window.sessionStorage),
      skipHydration: true,
      partialize: (state) => ({
        tasks: state.tasks.map((task) => ({ ...task, file: null })),
      }),
    },
  ),
);

/** 仍需关注的任务数 */
export function activeTaskCount(tasks: TaskRecord[]): number {
  return tasks.filter((task) => isOpenStatus(task.status)).length;
}

/** 创建任务标识 */
export function newTaskId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return 'task-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 10);
}
