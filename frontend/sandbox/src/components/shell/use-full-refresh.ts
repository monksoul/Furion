'use client';

import { useCallback } from 'react';
import { useSWRConfig } from 'swr';
import { useUi } from '@/stores/ui';

/** 全量刷新动作与进行状态。 */
export interface FullRefresh {
  /** 是否正在进行全量刷新。 */
  isRefreshing: boolean;
  /** 重新验证全部 SWR 键。 */
  refreshAll: () => void;
}

/**
 * 全量刷新
 *
 * 命令栏按钮与命令面板命令共用同一个状态；各数据区块的页内提示仍由
 * PageRefreshContext 汇总到页面标题旁，这里只表示这次全量动作在进行。
 *
 * @returns 全量刷新动作与进行状态
 */
export function useFullRefresh(): FullRefresh {
  const { mutate } = useSWRConfig();
  const isRefreshing = useUi((state) => state.isRefreshingAll);
  const setRefreshingAll = useUi((state) => state.setRefreshingAll);

  const refreshAll = useCallback(() => {
    setRefreshingAll(true);
    void mutate(() => true).finally(() => setRefreshingAll(false));
  }, [mutate, setRefreshingAll]);

  return { isRefreshing, refreshAll };
}
