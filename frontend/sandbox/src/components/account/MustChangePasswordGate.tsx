'use client';

import { useTranslations } from 'next-intl';
import { Languages } from 'lucide-react';
import { AppShell } from '@astryxdesign/core/AppShell';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Center } from '@astryxdesign/core/Center';
import { Divider } from '@astryxdesign/core/Divider';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { bootSession } from '@/lib/auth/boot';
import { renewAccessToken } from '@/lib/auth/session';
import { switchLocale } from '@/lib/locale-switch';
import { signOut } from '@/lib/auth/sign-out';
import { assignLocation } from '@/components/account/navigation';
import { ChangePasswordFields } from '@/components/account/ChangePasswordFields';

/** 阻断门模式 */
export type MustChangePasswordGateMode = 'password' | 'access';

/** 强制改密门属性 */
export interface MustChangePasswordGateProps {
  /** 当前语言 */
  locale: string;
  /** 阻断模式 强制改密或管理访问被拒绝 */
  mode?: MustChangePasswordGateMode;
}

/** 强制改密或受管访问被阻断时显示的页面 */
export function MustChangePasswordGate({ locale, mode = 'password' }: MustChangePasswordGateProps) {
  const t = useTranslations('auth');
  const accountT = useTranslations('account');
  const common = useTranslations('common');
  const commandBarT = useTranslations('commandBar');
  const base = useAdminBase(locale);
  const passwordMode = mode === 'password';

  const leave = (): void => {
    void signOut().finally(() => assignLocation(consoleHref(base, locale, 'login')));
  };

  const retry = (): void => {
    void renewAccessToken(true)
      .catch(() => 'transient' as const)
      .then(() => bootSession(true));
  };

  return (
    <AppShell variant="wash">
      <Center axis="both" minHeight="100dvh" padding={5} width="100%">
        <VStack gap={4} width="100%" maxWidth={520}>
          <Card elevation="low">
            <VStack gap={4}>
              <HStack gap={2} vAlign="start" justify="between" width="100%">
                <VStack gap={1}>
                  <Heading level={1}>{t('manageBlockedTitle')}</Heading>
                  <Text type="supporting">
                    {passwordMode ? t('manageBlockedDescription') : t('accessBlockedDescription')}
                  </Text>
                </VStack>
                <IconButton
                  label={commandBarT('language')}
                  tooltip={commandBarT('language')}
                  variant="ghost"
                  size="sm"
                  icon={<Icon icon={Languages} size="sm" />}
                  onClick={() => switchLocale(locale)}
                />
              </HStack>
              {passwordMode ? (
                <ChangePasswordFields locale={locale} base={base} submitFullWidth />
              ) : (
                <HStack gap={2} wrap="wrap">
                  <Button label={common('retry')} variant="primary" onClick={retry} />
                  <Button label={accountT('signOut')} variant="secondary" onClick={leave} />
                </HStack>
              )}
              {passwordMode ? (
                <>
                  <Divider />
                  <Button label={accountT('signOut')} variant="ghost" onClick={leave} />
                </>
              ) : null}
            </VStack>
          </Card>
        </VStack>
      </Center>
    </AppShell>
  );
}
