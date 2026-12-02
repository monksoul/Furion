'use client';

import { useTranslations } from 'next-intl';

const KEYS = {
  trace: 'levelTrace',
  debug: 'levelDebug',
  information: 'levelInformation',
  warning: 'levelWarning',
  error: 'levelError',
  critical: 'levelCritical'
} as const;

/**
 * 把日志与事件级别翻译为当前语言
 *
 * 未知级别显示 `levelUnknown`
 */
export function useLogLevelLabel(): (level: string) => string {
  const t = useTranslations('observe');
  return (level: string) => {
    const key = KEYS[level.toLowerCase() as keyof typeof KEYS];
    return key === undefined ? t('levelUnknown') : t(key);
  };
}
