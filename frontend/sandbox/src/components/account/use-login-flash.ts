'use client';

import { useEffect, useState } from 'react';
import { SESSION_KEYS, isFlashMessage, type FlashMessage } from '@/lib/constants';

/** 读取并清除一次性提示 */
export function useLoginFlash(): FlashMessage | null {
  const [flash, setFlash] = useState<FlashMessage | null>(null);

  useEffect(() => {
    let stored: string | null;
    try {
      stored = window.sessionStorage.getItem(SESSION_KEYS.flash);
      if (isFlashMessage(stored)) window.sessionStorage.removeItem(SESSION_KEYS.flash);
    } catch {
      stored = null;
    }
    setFlash(isFlashMessage(stored) ? stored : null);
  }, []);

  return flash;
}
