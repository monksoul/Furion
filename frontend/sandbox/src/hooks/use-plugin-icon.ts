'use client';

import { useEffect, useState } from 'react';
import { apiRequestBlob } from '@/lib/api/client';

/** 读取插件图标并返回可交给 img 的对象地址 */
export function usePluginIcon(iconUrl: string | null): string | null {
  const [source, setSource] = useState<string | null>(null);

  useEffect(() => {
    if (iconUrl === null) {
      setSource(null);
      return;
    }

    const controller = new AbortController();
    let objectUrl: string | null = null;
    let canceled = false;

    void (async () => {
      try {
        const blob = await apiRequestBlob(iconUrl, {
          absolute: true,
          signal: controller.signal,
          headers: { Accept: 'image/*' },
        });
        if (canceled) return;
        objectUrl = URL.createObjectURL(blob);
        setSource(objectUrl);
      } catch {
        if (!canceled) setSource(null);
      }
    })();

    return () => {
      canceled = true;
      controller.abort();
      if (objectUrl !== null) URL.revokeObjectURL(objectUrl);
      setSource(null);
    };
  }, [iconUrl]);

  return source;
}
