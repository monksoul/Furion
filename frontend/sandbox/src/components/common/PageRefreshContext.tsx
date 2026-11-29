'use client';

import { createContext, useContext, useEffect, useId } from 'react';

/** 页面刷新状态登记函数。 */
export type PageRefreshSetter = (id: string, refreshing: boolean) => void;

/** 页面刷新状态上下文；不在 PageLayout 内时为空。 */
export const PageRefreshContext = createContext<PageRefreshSetter | null>(null);

/**
 * 把当前数据区域的刷新状态登记到页面头部。
 *
 * @returns 是否位于 PageLayout 内；为假时调用方应显示局部刷新提示
 */
export function usePageRefresh(isRefreshing: boolean): boolean {
  const setId = useContext(PageRefreshContext);
  const id = useId();

  useEffect(() => {
    if (setId === null) {
      return;
    }

    setId(id, isRefreshing);
    return () => setId(id, false);
  }, [id, isRefreshing, setId]);

  return setId !== null;
}
