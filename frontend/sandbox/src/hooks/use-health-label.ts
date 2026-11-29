'use client';

import { useTranslations } from 'next-intl';

const KNOWN = new Set(['healthy', 'degraded', 'unhealthy']);

/** 把宿主健康状态翻译为当前语言；未知值显示“未知”。 */
export function useHealthLabel(): (status: string) => string {
  const t = useTranslations('status');
  return (status: string) => t(KNOWN.has(status) ? (status as 'healthy' | 'degraded' | 'unhealthy') : 'unknown');
}
