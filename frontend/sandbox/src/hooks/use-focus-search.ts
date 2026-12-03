'use client';

import { useEffect, useRef } from 'react';

/** `/` 快捷键派发的自定义事件名 */
export const FOCUS_SEARCH_EVENT = 'furion:focus-search';

/** 已挂载的搜索焦点目标数量 */
const registered = new Set<symbol>();

/** 主内容区里可聚焦的搜索控件 */
function fallbackTarget(): HTMLElement | null {
  if (typeof document === 'undefined') return null;
  const root = document.querySelector('main') ?? document.body;
  const combobox = root.querySelector<HTMLElement>('[role="combobox"]:not([aria-disabled="true"])');
  if (combobox !== null) return combobox;
  return root.querySelector<HTMLElement>('input:not([type="hidden"]):not([disabled])');
}

/** 当前页面的搜索或筛选控件响应全局 `/` 快捷键 */
export function useFocusSearch(ref?: React.RefObject<HTMLElement | null>): void {
  const id = useRef<symbol>(Symbol('focus-search'));

  useEffect(() => {
    const key = id.current;
    registered.add(key);
    const handler = (): void => {
      const target = ref?.current ?? fallbackTarget();
      if (target === null) return;
      target.focus();
      if (target instanceof HTMLInputElement && target.type !== 'checkbox') target.select();
    };
    window.addEventListener(FOCUS_SEARCH_EVENT, handler);
    return () => {
      registered.delete(key);
      window.removeEventListener(FOCUS_SEARCH_EVENT, handler);
    };
  }, [ref]);
}

/** 当前页面是否注册了可聚焦的搜索目标 */
export function hasFocusSearchTarget(): boolean {
  return registered.size > 0;
}
