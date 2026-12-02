'use client';

import { useTranslations } from 'next-intl';
import { AppShell } from '@astryxdesign/core/AppShell';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Center } from '@astryxdesign/core/Center';
import { Divider } from '@astryxdesign/core/Divider';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { signOut } from '@/lib/auth/sign-out';
import { useSession } from '@/stores/session';
import { assignLocation } from '@/components/account/navigation';
import { ChangePasswordFields } from '@/components/account/ChangePasswordFields';
import { loginStyles } from '@/components/account/login.stylex';

/** 强制改密门属性 */
export interface MustChangePasswordGateProps {
  /** 当前语言 */
  locale: string;
}

/** 强制改密或受管访问被阻断时显示的页面 */
export function MustChangePasswordGate({ locale }: MustChangePasswordGateProps) {
  const t = useTranslations('auth');
  const accountT = useTranslations('account');
  const base = useAdminBase(locale);
  const mustChangePassword = useSession((state) => state.account?.mustChangePassword === true);
  const titleKey = mustChangePassword ? 'mustChangePasswordTitle' : 'manageBlockedTitle';
  const descriptionKey = mustChangePassword ? 'mustChangePasswordDescription' : 'manageBlockedDescription';

  const leave = (): void => {
    void signOut().finally(() => assignLocation(consoleHref(base, locale, 'login')));
  };

  return (
    <AppShell variant="surface">
      <Center axis="both" minHeight="100dvh" padding={5} width="100%" xstyle={loginStyles.blueprint}>
        <VStack gap={4} width="100%" maxWidth={520}>
          <Card padding={5} elevation="med">
            <VStack gap={4}>
              <VStack gap={1}>
                <Heading level={1}>{t(titleKey)}</Heading>
                <Text type="supporting">{t(descriptionKey)}</Text>
              </VStack>
              <ChangePasswordFields locale={locale} base={base} />
              <Divider />
              <Button label={accountT('signOut')} variant="ghost" onClick={leave} />
            </VStack>
          </Card>
        </VStack>
      </Center>
    </AppShell>
  );
}
