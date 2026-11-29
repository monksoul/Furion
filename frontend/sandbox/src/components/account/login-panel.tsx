'use client';

import { useTranslations } from 'next-intl';
import { Languages } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { switchLocale } from '@/lib/locale-switch';
import type { FlashMessage } from '@/lib/constants';
import { LoginFlash } from '@/components/account/login-flash';
import { LoginForm } from '@/components/account/login-form';

/** 登录卡片属性。 */
export interface LoginPanelProps {
  /** 当前语言，用于语言切换与登录后路由。 */
  locale: string;
  /** 登录成功后跳回的站内地址。 */
  returnTo: string;
  /** 跳转前写入的一次性提示。 */
  flash: FlashMessage | null;
}

/**
 * 登录卡片
 *
 * 页面唯一的 h1 在卡片顶部，语言切换与一次性提示紧随其后。
 * 带真实回跳目标时额外说明本次会话已结束；提示条不改变表单行为。
 */
export function LoginPanel({ locale, returnTo, flash }: LoginPanelProps) {
  const t = useTranslations();
  const base = useAdminBase(locale);
  const hasReturnTarget = returnTo !== consoleHref(base, locale, 'overview');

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
      {hasReturnTarget ? (
        <Banner
          status="info"
          title={t('auth.sessionExpiredTitle')}
          description={t('auth.sessionExpiredDescription')}
          container="card"
          collapsible={false}
        />
      ) : null}
      <LoginForm returnTo={returnTo} />
    </VStack>
  );
}
