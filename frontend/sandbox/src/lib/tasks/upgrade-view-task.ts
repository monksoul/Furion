import { SESSION_KEYS } from '@/lib/constants';

/** 恢复指针有效期 */
const POINTER_TTL_MS = 5 * 60_000;

/** 升级视图当前任务的恢复指针 */
export interface UpgradeTaskPointer {
  /** 升级目标插件标识 */
  targetId: string;
  /** 任务标识 */
  taskId: string;
  /** 写入时刻 */
  createdAt: number;
}

/** 读取升级视图当前任务的标识 */
export function readUpgradeTaskPointer(targetId: string | null): string | null {
  if (targetId === null || typeof window === 'undefined') return null;
  try {
    const raw = window.sessionStorage.getItem(SESSION_KEYS.upgradeTask);
    if (raw === null) return null;
    const parsed = JSON.parse(raw) as Partial<UpgradeTaskPointer> | null;
    if (parsed === null || parsed.targetId !== targetId) return null;
    if (typeof parsed.taskId !== 'string' || parsed.taskId.length === 0) return null;
    if (typeof parsed.createdAt !== 'number' || Date.now() - parsed.createdAt >= POINTER_TTL_MS) return null;
    return parsed.taskId;
  } catch {
    return null;
  }
}

/** 写入升级视图当前任务的标识 */
export function writeUpgradeTaskPointer(targetId: string, taskId: string): void {
  if (typeof window === 'undefined') return;
  try {
    const pointer: UpgradeTaskPointer = { targetId, taskId, createdAt: Date.now() };
    window.sessionStorage.setItem(SESSION_KEYS.upgradeTask, JSON.stringify(pointer));
  } catch {
    return;
  }
}

/** 清除升级视图当前任务的标识 */
export function clearUpgradeTaskPointer(): void {
  if (typeof window === 'undefined') return;
  try {
    window.sessionStorage.removeItem(SESSION_KEYS.upgradeTask);
  } catch {
    return;
  }
}
