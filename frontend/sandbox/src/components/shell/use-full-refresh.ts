'use client';

import { useCallback } from 'react';
import { refreshAllSurfaces } from '@/lib/api/refresh-all';
import { useUi } from '@/stores/ui';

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
