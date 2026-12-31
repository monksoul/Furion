'use client';

import { useEffect, useState } from 'react';
import { Package } from 'lucide-react';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { apiRequestBlob } from '@/lib/api/client';

/** 源包图标属性 */
export interface FeedPackageIconProps {
  /** 源标识 */
  sourceId: string;
  /** 插件标识 */
  pluginId: string;
  /** 版本号 */
  version: string;
  /** 是否提供图标 */
  hasIcon: boolean;
  /** 图标边长，默认 32 */
  size?: 16 | 20 | 24 | 32 | 40 | 48;
}

/** 源包图标 */
export function FeedPackageIcon({ sourceId, pluginId, version, hasIcon, size = 32 }: FeedPackageIconProps) {
  const [source, setSource] = useState<string | null>(null);
  const fallbackSize = size >= 40 ? 'lg' : size >= 24 ? 'md' : 'sm';

  useEffect(() => {
    if (!hasIcon) {
      setSource(null);
      return;
    }

    const controller = new AbortController();
    let objectUrl: string | null = null;
    let canceled = false;
    void (async () => {
      try {
        const path =
          'plugins/sources/' +
          encodeURIComponent(sourceId) +
          '/packages/' +
          encodeURIComponent(pluginId) +
          '/icon?version=' +
          encodeURIComponent(version);
        const blob = await apiRequestBlob(path, { signal: controller.signal, headers: { Accept: 'image/*' } });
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
  }, [sourceId, pluginId, version, hasIcon]);

  return (
    <HStack width={size} height={size} vAlign="center" justify="center">
      {source !== null ? (
        <img src={source} alt="" width={size} height={size} loading="lazy" decoding="async" />
      ) : (
        <Icon icon={Package} size={fallbackSize} color="secondary" />
      )}
    </HStack>
  );
}
