'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { SESSION_KEYS, isFlashMessage, type FlashMessage } from '@/lib/constants';
import { FLASH_DESCRIPTION_KEYS } from '@/components/account/login-model';

/** 一次性提示的语气与读屏角色 */
const FLASH_PRESENTATION: Record<FlashMessage, { status: 'success' | 'warning'; role: 'status' | 'alert' }> = {
  'auth.passwordChanged': { status: 'success', role: 'status' },
  'auth.revokeFailed': { status: 'warning', role: 'alert' },
  'auth.sessionExpired': { status: 'warning', role: 'alert' }
};

/** 一次性提示的标题文案键 */
const FLASH_TITLE_KEYS: Record<FlashMessage, string> = {
  'auth.passwordChanged': 'auth.passwordChanged',
  'auth.revokeFailed': 'auth.revokeFailed',
  'auth.sessionExpired': 'auth.sessionExpiredTitle'
};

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

/** 一次性提示条属性 */
export interface LoginFlashProps {
  /** 跳转前写入的提示键 */
  flash: FlashMessage;
}

/** 登录页的一次性提示条，按提示类型选择语气 */
export function LoginFlash({ flash }: LoginFlashProps) {
  const t = useTranslations();
  const presentation = FLASH_PRESENTATION[flash];

  return (
    <Banner
      status={presentation.status}
      role={presentation.role}
      title={t(FLASH_TITLE_KEYS[flash])}
      description={t(FLASH_DESCRIPTION_KEYS[flash])}
      container="card"
      collapsible={false}
    />
  );
}
