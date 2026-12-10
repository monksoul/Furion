'use client';

import { useCallback, useEffect } from 'react';
import { refreshAllSurfaces } from '@/lib/api/refresh-all';
import { useUi } from '@/stores/ui';

/** 进入页面后等待后台落账的刷新时点：1s / 3s / 10s / 18s / 25s */
const OVERVIEW_REFRESH_DELAYS = [1000, 3000, 10_000, 18_000, 25_000];

/** 全量刷新动作与进行状态 */
export interface FullRefresh {
  /** 是否正在进行全量刷新 */
  isRefreshing: boolean;
  /** 重新验证全部 SWR 键 */
  refreshAll: () => void;
}

/** 全量刷新数据的钩子 */
export function useFullRefresh(): FullRefresh {
  const isRefreshing = useUi((state) => state.isRefreshingAll);

  const refreshAll = useCallback(() => {
    void refreshAllSurfaces();
  }, []);

  return { isRefreshing, refreshAll };
}

/** 页面每次挂载时按 1/3/10/18/25 秒触发全量刷新，离开页面时取消未触发的刷新 */
export function useScheduledFullRefresh(): void {
  useEffect(() => {
    const timers = OVERVIEW_REFRESH_DELAYS.map((delay) =>
      setTimeout(() => {
        void refreshAllSurfaces();
      }, delay),
    );
    return () => {
      for (const timer of timers) clearTimeout(timer);
    };
  }, []);
}
