'use client';

import { create } from 'zustand';

/** 受互斥约束的四个覆盖层 */
type OverlayKey = 'paletteOpen' | 'shortcutsOpen' | 'attentionOpen' | 'taskTrayOpen';

/** 覆盖层属性的初始值 */
const CLOSED = {
  paletteOpen: false,
  shortcutsOpen: false,
  attentionOpen: false,
  taskTrayOpen: false,
} as const;

/** 只打开指定覆盖层、其余关闭的补丁 */
function openedOnly(key: OverlayKey): Record<OverlayKey, boolean> {
  return { ...CLOSED, [key]: true };
}

interface UiState extends Record<OverlayKey, boolean> {
  /** 全量刷新是否正在进行 */
  isRefreshingAll: boolean;
  /** 打开或关闭命令面板 */
  setPaletteOpen: (open: boolean) => void;
  /** 打开或关闭快捷键帮助 */
  setShortcutsOpen: (open: boolean) => void;
  /** 打开或关闭待处理抽屉 */
  setAttentionOpen: (open: boolean) => void;
  /** 打开或关闭任务托盘 */
  setTaskTrayOpen: (open: boolean) => void;
  /** 记录全量刷新状态 */
  setRefreshingAll: (isRefreshing: boolean) => void;
}

/** 全局覆盖层开关 */
export const useUi = create<UiState>()((set) => ({
  ...CLOSED,
  isRefreshingAll: false,
  setPaletteOpen: (open) => set(open ? openedOnly('paletteOpen') : { paletteOpen: false }),
  setShortcutsOpen: (open) => set(open ? openedOnly('shortcutsOpen') : { shortcutsOpen: false }),
  setAttentionOpen: (open) => set(open ? openedOnly('attentionOpen') : { attentionOpen: false }),
  setTaskTrayOpen: (open) => set(open ? openedOnly('taskTrayOpen') : { taskTrayOpen: false }),
  setRefreshingAll: (isRefreshingAll) => set({ isRefreshingAll }),
}));

/** 打开任务托盘 */
export function openTaskTray(): void {
  useUi.getState().setTaskTrayOpen(true);
}
