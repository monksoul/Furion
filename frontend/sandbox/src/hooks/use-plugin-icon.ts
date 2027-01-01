'use client';

import { useEffect, useState } from 'react';
import { apiRequestBlob } from '@/lib/api/client';

/** 同一图标地址的共享条目 */
interface IconEntry {
  /** 仍在使用该图标的组件数 */
  refs: number;
  /** 读取图标并生成对象地址 */
  promise: Promise<string | null>;
}

/** 正在使用的插件图标缓存 */
const iconCache = new Map<string, IconEntry>();

/** 读取图标并生成对象地址，失败时返回 null */
async function loadIcon(iconUrl: string): Promise<string | null> {
  try {
    const blob = await apiRequestBlob(iconUrl, { absolute: true, headers: { Accept: 'image/*' } });
    return URL.createObjectURL(blob);
  } catch {
    return null;
  }
}

/** 获取共享图标条目 */
function acquireIcon(iconUrl: string): IconEntry {
  const existing = iconCache.get(iconUrl);
  if (existing !== undefined) {
    existing.refs += 1;
    return existing;
  }
  const entry: IconEntry = { refs: 1, promise: loadIcon(iconUrl) };
  iconCache.set(iconUrl, entry);
  return entry;
}

/** 释放共享图标条目，无人使用时回收对象地址 */
function releaseIcon(iconUrl: string, entry: IconEntry): void {
  entry.refs -= 1;
  if (entry.refs > 0) return;
  iconCache.delete(iconUrl);
  void entry.promise.then((objectUrl) => {
    if (objectUrl !== null) URL.revokeObjectURL(objectUrl);
  });
}

/** 读取插件图标并返回可交给 img 的对象地址 */
export function usePluginIcon(iconUrl: string | null): string | null {
  const [source, setSource] = useState<string | null>(null);

  useEffect(() => {
    setSource(null);
    if (iconUrl === null) return;
    let active = true;
    const entry = acquireIcon(iconUrl);
    void entry.promise.then((objectUrl) => {
      if (active) setSource(objectUrl);
    });
    return () => {
      active = false;
      releaseIcon(iconUrl, entry);
    };
  }, [iconUrl]);

  return source;
}
