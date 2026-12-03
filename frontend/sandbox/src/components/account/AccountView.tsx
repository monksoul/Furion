'use client';

import { useState } from 'react';
import { useTranslations } from 'next-intl';
import { RefreshCw, UserCog } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { PageLayout } from '@/components/common/PageLayout';
import { AccountIdentitySection } from '@/components/account/AccountIdentitySection';
import { AccountPermissionsSection } from '@/components/account/AccountPermissionsSection';
import { AccountPreferencesSection } from '@/components/account/AccountPreferencesSection';
import { AccountPasswordSection } from '@/components/account/AccountPasswordSection';
import { assignLocation } from '@/components/account/navigation';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { useWideDesktop } from '@/lib/media';
import { signOut } from '@/lib/auth/sign-out';
import { useSession } from '@/stores/session';

/** 账户页属性 */
interface AccountViewProps {
  /** 当前语言 */
  locale: string;
}

/** 账户页，显示身份、权限、偏好和改密区块 */
export function AccountView({ locale }: AccountViewProps) {
  const t = useTranslations('account');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const wide = useWideDesktop();
  // 退出登录请求进行中：按钮显示加载态，同时挡住重复点击
  const [signingOut, setSigningOut] = useState(false);

  /** 退出登录并回到登录页；进行中直接返回 */
  const signOutNow = async (): Promise<void> => {
    if (signingOut) return;
    setSigningOut(true);
    await signOut();
    assignLocation(consoleHref(base, locale, 'login'));
  };

  if (account === null) {
    return (
      <PageLayout title={t('title')} description={t('subtitle')}>
        <EmptyState
          headingLevel={2}
          title={t('sessionMissingTitle')}
          description={t('sessionMissingDescription')}
          icon={<Icon icon={UserCog} size="lg" color="secondary" />}
          actions={
            <Button
              label={t('reload')}
              variant="secondary"
              icon={<Icon icon={RefreshCw} size="sm" />}
              onClick={() => window.location.reload()}
            />
          }
        />
      </PageLayout>
    );
  }

  return (
    <PageLayout
      title={t('title')}
      description={t('subtitle')}

    >
      <VStack gap={0}>
        <AccountIdentitySection
          account={account}
          locale={locale}
          isSigningOut={signingOut}
          onSignOut={() => void signOutNow()}
        />
        {wide ? (
          <Grid columns={2} gap={0} align="start">
            <VStack gap={0}>
              <AccountPreferencesSection locale={locale} />
              <AccountPermissionsSection account={account} />
            </VStack>
            <AccountPasswordSection locale={locale} base={base} />
          </Grid>
        ) : (
          <VStack gap={0}>
            <AccountPreferencesSection locale={locale} />
            <AccountPasswordSection locale={locale} base={base} />
            <AccountPermissionsSection account={account} />
          </VStack>
        )}
      </VStack>
    </PageLayout>
  );
}
