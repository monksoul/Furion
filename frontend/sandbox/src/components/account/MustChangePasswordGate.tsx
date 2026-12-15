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
import { switchLocale } from '@/lib/locale-switch';
import { signOut } from '@/lib/auth/sign-out';
import { assignLocation } from '@/components/account/navigation';
import { ChangePasswordFields } from '@/components/account/ChangePasswordFields';

/** 强制改密门属性 */
export interface MustChangePasswordGateProps {
  /** 当前语言 */
  locale: string;
}

/** 强制改密或受管访问被阻断时显示的页面 */
export function MustChangePasswordGate({ locale }: MustChangePasswordGateProps) {
  const t = useTranslations('auth');
  const accountT = useTranslations('account');
  const commandBarT = useTranslations('commandBar');
  const base = useAdminBase(locale);

  const leave = (): void => {
    void signOut().finally(() => assignLocation(consoleHref(base, locale, 'login')));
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
                  <Text type="supporting">{t('manageBlockedDescription')}</Text>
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
              <ChangePasswordFields locale={locale} base={base} submitFullWidth />
              <Divider />
              <Button label={accountT('signOut')} variant="ghost" onClick={leave} />
            </VStack>
          </Card>
        </VStack>
      </Center>
    </AppShell>
  );
}
