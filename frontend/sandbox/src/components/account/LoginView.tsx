'use client';

import { useEffect, useMemo } from 'react';
import { useTranslations } from 'next-intl';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { AppShell } from '@astryxdesign/core/AppShell';
import { Center } from '@astryxdesign/core/Center';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Section } from '@astryxdesign/core/Section';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { useAdminBase } from '@/lib/location';
import { useQueryParams } from '@/lib/query';
import { useAuthProviders, useFirstSetupStatus } from '@/lib/api/hooks';
import { SANDBOX_VERSION } from '@/lib/version';
import { useSession } from '@/stores/session';
import { BrandMark } from '@/components/common/BrandMark';
import { BootSurface } from '@/components/common/BootSurface';
import { safeReturnTo } from '@/components/account/login-model';
import { setupEntryHref } from '@/components/account/setup-model';
import { useLoginFlash } from '@/components/account/use-login-flash';
import { LoginBrandPanel } from '@/components/account/LoginBrandPanel';
import { LoginPanel } from '@/components/account/LoginPanel';
import { replaceLocation } from '@/components/account/navigation';

export { safeReturnTo } from '@/components/account/login-model';

/** 登录页属性 */
interface LoginViewProps {
  /** 当前语言 */
  locale: string;
}

/** 登录页 */
export function LoginView({ locale }: LoginViewProps) {
  const t = useTranslations();
  const base = useAdminBase(locale);
  const params = useQueryParams();
  const isSplit = useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.lg}px)`, true);
  const accountStatus = useSession((state) => state.status);
  const flash = useLoginFlash();
  const returnTo = useMemo(() => safeReturnTo(params.get('returnTo'), base, locale), [base, locale, params]);
  const providers = useAuthProviders();
  const setupProviderIds = useMemo(
    () => providers.data?.filter((provider) => provider.supportsSetup).map((provider) => provider.pluginId) ?? null,
    [providers.data],
  );
  const setupStatus = useFirstSetupStatus(setupProviderIds, {
    enabled: accountStatus !== 'authenticated',
  });

  useEffect(() => {
    if (accountStatus === 'authenticated') {
      replaceLocation(returnTo);
      return;
    }
    if (accountStatus === 'anonymous' && setupStatus.data?.status.setupRequired === true) {
      replaceLocation(setupEntryHref(base, locale, returnTo));
    }
  }, [accountStatus, base, locale, returnTo, setupStatus.data]);

  const setupPending =
    setupStatus.data?.status.setupRequired === true ||
    (accountStatus !== 'authenticated' &&
      (providers.isLoading || (providers.data !== undefined && providers.data.length > 0 && setupStatus.isLoading)));

  if (setupPending) {
    return <BootSurface />;
  }

  const form = <LoginPanel locale={locale} returnTo={returnTo} flash={flash} />;
  const footer = (
    <VStack gap={1} hAlign="center">
      <Text type="supporting">{t('auth.securityNote')}</Text>
      <Text type="supporting">
        {t('app.name')} {SANDBOX_VERSION}
      </Text>
    </VStack>
  );

  if (isSplit) {
    return (
      <AppShell variant="wash">
        <Center axis="both" minHeight="100dvh" padding={5} width="100%">
          <VStack gap={4} width="100%" maxWidth={900} hAlign="center">
            <Card padding={0} width="100%" elevation="low">
              <HStack gap={0} vAlign="stretch">
                <Section variant="muted" padding={6} paddingBlock={8} width="50%" dividers={['end']}>
                  <LoginBrandPanel />
                </Section>
                <Section padding={6} paddingBlock={8} width="50%">
                  <VStack height="100%" justify="center">
                    {form}
                  </VStack>
                </Section>
              </HStack>
            </Card>
            {footer}
          </VStack>
        </Center>
      </AppShell>
    );
  }

  return (
    <AppShell variant="wash">
      <Center axis="both" minHeight="100dvh" padding={5} width="100%">
        <VStack gap={6} width="100%" maxWidth={400} hAlign="center">
          <VStack gap={2} hAlign="center">
            <BrandMark size={40} />
            <VStack gap={0.5} hAlign="center">
              <Text type="large" weight="bold">
                {t('app.name')}
              </Text>
              <Text type="supporting">{t('app.tagline')}</Text>
            </VStack>
          </VStack>
          <Card width="100%" elevation="low">
            {form}
          </Card>
          {footer}
        </VStack>
      </Center>
    </AppShell>
  );
}
