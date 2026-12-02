'use client';

import { useTranslations } from 'next-intl';
import { Languages } from 'lucide-react';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { switchLocale } from '@/lib/locale-switch';
import type { FlashMessage } from '@/lib/constants';
import { LoginFlash } from '@/components/account/login-flash';
import { LoginForm } from '@/components/account/login-form';

/** 登录卡片属性 */
export interface LoginPanelProps {
  /** 当前语言 */
  locale: string;
  /** 登录成功后跳回的站内地址 */
  returnTo: string;
  /** 跳转前写入的一次性提示 */
  flash: FlashMessage | null;
}

/** 登录卡片，含标题、语言切换、提示条和登录表单 */
export function LoginPanel({ locale, returnTo, flash }: LoginPanelProps) {
  const t = useTranslations();

  return (
    <VStack gap={4}>
      <HStack gap={2} vAlign="start" justify="between" width="100%">
        <VStack gap={1}>
          <Heading level={1}>{t('auth.title')}</Heading>
          <Text type="supporting">{t('auth.subtitle')}</Text>
        </VStack>
        <IconButton
          label={t('commandBar.language')}
          tooltip={t('commandBar.language')}
          variant="ghost"
          icon={<Icon icon={Languages} size="sm" />}
          onClick={() => switchLocale(locale)}
        />
      </HStack>
      {flash !== null ? <LoginFlash flash={flash} /> : null}
      <LoginForm returnTo={returnTo} />
    </VStack>
  );
}
