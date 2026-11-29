'use client';

import { useEffect, useMemo, useRef, useState } from 'react';
import { useLocation } from '@/lib/location';

/** query 变更如何参与浏览器历史。 */
export type QueryWriteMode = 'push' | 'replace';

/** 把实时 query 读成稳定的 URLSearchParams 对象。 */
export function useQueryParams(): URLSearchParams {
  const location = useLocation();
  return useMemo(() => {
    const index = location.indexOf('?');
    return new URLSearchParams(index >= 0 ? location.slice(index + 1) : '');
  }, [location]);
}

/** 不经过 Next.js 导航更新查询串。 */
export function writeQuery(
  mutate: (params: URLSearchParams) => void,
  mode: QueryWriteMode = 'replace'
): void {
  if (typeof window === 'undefined') return;
  const url = new window.URL(window.location.href);
  const params = new URLSearchParams(url.search);
  mutate(params);
  const search = params.toString();
  const next = url.pathname + (search.length > 0 ? '?' + search : '') + url.hash;
  if (mode === 'push') {
    window.history.pushState(window.history.state, '', next);
  } else {
    window.history.replaceState(window.history.state, '', next);
  }
  window.dispatchEvent(new Event('furion:location'));
}

/** 写入一个 query 键，值为空或 null 时删除。 */
export function setQueryValue(key: string, value: string | null, mode: QueryWriteMode = 'replace'): void {
  writeQuery((params) => {
    if (value === null || value.length === 0) params.delete(key);
    else params.set(key, value);
  }, mode);
}

/** 对写入 URL 的输入值做防抖。 */
export function useDebouncedValue<T>(value: T, delayMs = 250): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timeout = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timeout);
  }, [value, delayMs]);
  return debounced;
}

/**
 * 以地址为最终来源的输入草稿。
 *
 * 输入时立刻更新草稿，光标不会被延迟写入的地址值覆盖；地址被外部改动
 * （浏览器前进后退、分享链接、命令面板跳转）时草稿跟随重置，输入框不会
 * 与地址栏显示不同的筛选值。
 */
export function useUrlDraft(key: string, params: URLSearchParams): [string, (value: string) => void] {
  const urlValue = params.get(key) ?? '';
  const [draft, setDraft] = useState(urlValue);
  const [synced, setSynced] = useState(urlValue);
  if (urlValue !== synced) {
    setSynced(urlValue);
    setDraft(urlValue);
  }
  return [draft, setDraft];
}

/**
 * 筛选变化时把页码退回第一页
 *
 * 首次渲染不写入任何东西，直接刷新或分享带 page 的地址时停在原页。
 * 只有筛选值真的变了才删除 page，深链不能被自己改写。
 *
 * @param filters 参与比较的筛选值
 */
export function useResetPageOnFilterChange(filters: readonly (string | null)[]): void {
  const signature = filters.map((value) => value ?? '').join('\u0000');
  const previous = useRef<string | null>(null);
  useEffect(() => {
    const last = previous.current;
    previous.current = signature;
    if (last === null || last === signature) return;
    if (!new URLSearchParams(window.location.search).has('page')) return;
    writeQuery((next) => next.delete('page'), 'replace');
  }, [signature]);
}

/** 读取枚举 query 值，只接受已知成员。 */
export function readEnum<T extends string>(params: URLSearchParams, key: string, allowed: readonly T[]): T | null {
  const value = params.get(key);
  if (value === null) return null;
  return (allowed as readonly string[]).includes(value) ? (value as T) : null;
}

/** 读取正整数页码，非法输入归到第一页。 */
export function readPage(params: URLSearchParams, key = 'page'): number {
  const raw = Number(params.get(key) ?? '1');
  return Number.isFinite(raw) && raw >= 1 ? Math.trunc(raw) : 1;
}

/** 用类型化值构造带查询串的路径。 */
export function withQuery(path: string, values: Record<string, string | number | boolean | null | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '' || value === false) continue;
    params.set(key, String(value));
  }
  const search = params.toString();
  return search.length > 0 ? path + '?' + search : path;
}

/**
 * 跳转到带查询串的控制台地址
 *
 * 同路径直接写入 query 并通知订阅者；跨页面必须整页导航，
 * Next 路由会在查询串后追加尾斜杠。
 *
 * @param href 目标地址
 */
export function goToQueryUrl(href: string): void {
  const url = new URL(href, window.location.origin);
  if (url.pathname === window.location.pathname) {
    const params = new URLSearchParams(url.search);
    writeQuery((next) => {
      for (const key of [...next.keys()]) next.delete(key);
      params.forEach((value, key) => next.set(key, value));
    }, 'push');
    return;
  }
  window.location.assign(url.pathname + url.search + url.hash);
}
