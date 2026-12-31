'use client';

import { useCallback } from 'react';
import { useTranslations } from 'next-intl';
import { useToast } from '@astryxdesign/core/Toast';

/** 写入成功后回读，失败时给出非阻塞提示 */
export function useRefreshAfterWrite(): (run: () => Promise<unknown>) => Promise<boolean> {
  const t = useTranslations('common');
  const toast = useToast();
  return useCallback(
    async (run: () => Promise<unknown>): Promise<boolean> => {
      try {
        await run();
        return true;
      } catch {
        toast({ type: 'error', uniqueID: 'refresh-after-write', body: t('refreshAfterWriteFailed') });
        return false;
      }
    },
    [t, toast],
  );
}
