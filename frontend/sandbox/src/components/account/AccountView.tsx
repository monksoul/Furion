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

/** 璐︽埛椤靛睘鎬?*/
interface AccountViewProps {
  /** 褰撳墠璇█ */
  locale: string;
}

/** 璐︽埛椤?*/
export function AccountView({ locale }: AccountViewProps) {
  const t = useTranslations('account');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const wide = useWideDesktop();
  const [signingOut, setSigningOut] = useState(false);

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
    <PageLayout title={t('title')} description={t('subtitle')}>
      <VStack gap={0}>
        <AccountIdentitySection
          account={account}
          locale={locale}
          isSigningOut={signingOut}
          onSignOut={() => void signOutNow()}
        />
        {wide ? (
          <Grid columns={{ minWidth: 320, max: 2, repeat: 'fit' }} gap={0} align="start">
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
