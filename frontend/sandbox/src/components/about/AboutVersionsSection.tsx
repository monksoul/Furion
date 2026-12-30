'use client';

import { useLocale, useTranslations } from 'next-intl';
import { ArrowUpCircle } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { Icon } from '@astryxdesign/core/Icon';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageSection } from '@/components/common/PageSection';
import { consoleHref } from '@/lib/api/base';
import { useBootstrap } from '@/lib/api/hooks';
import { SANDBOX_PLUGIN_ID } from '@/lib/constants';
import { formatVersion } from '@/lib/format';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { SANDBOX_VERSION } from '@/lib/version';
import { useSession } from '@/stores/session';

/** 空文本占位符 */
const EMPTY_TEXT = '—';

/** 版本信息区块 */
export function AboutVersionsSection() {
  const t = useTranslations('about');
  const runtimeT = useTranslations('runtime');
  const locale = useLocale();
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const canUpgrade = account?.capabilities.pluginsUpgrade === true;
  const bootstrap = useBootstrap({ enabled: canPlugins });
  const upgradeAction = canUpgrade ? (
    <Button
      label={t('upgradeOnline')}
      variant="secondary"
      size="sm"
      icon={<Icon icon={ArrowUpCircle} size="sm" />}
      onClick={() =>
        goToQueryUrl(consoleHref(base, locale, 'plugins?view=upgrade&id=' + encodeURIComponent(SANDBOX_PLUGIN_ID)))
      }
    />
  ) : undefined;

  return (
    <PageSection title={t('versions')} description={t('versionsDescription')} action={upgradeAction}>
      <VStack gap={4}>
        <AsyncSection
          isLoading={canPlugins && bootstrap.isLoading}
          isValidating={bootstrap.isValidating}
          error={bootstrap.error}
          hasData={bootstrap.data !== undefined}
          isEmpty={!canPlugins}
          onRetry={canPlugins ? () => void bootstrap.mutate() : undefined}
          skeleton={<LoadingSection rows={2} compact />}
          empty={<Banner status="info" title={t('bootstrapUnavailable')} collapsible={false} />}
        >
          <MetadataList columns={1} label={{ position: 'start' }}>
            <MetadataListItem label={runtimeT('brainVersion')}>
              <Code>{formatVersion(bootstrap.data?.brainVersion)}</Code>
            </MetadataListItem>
            <MetadataListItem label={t('routePrefix')}>
              <Text type="code" maxLines={1} wordBreak="break-all">
                {bootstrap.data?.apiPrefix ?? EMPTY_TEXT}
              </Text>
            </MetadataListItem>
          </MetadataList>
        </AsyncSection>
        <MetadataList columns={1} label={{ position: 'start' }}>
          <MetadataListItem label={t('sandboxVersion')}>
            <Code>{formatVersion(SANDBOX_VERSION)}</Code>
          </MetadataListItem>
        </MetadataList>
        <Text type="supporting" color="secondary">
          {t('versionsNote')}
        </Text>
      </VStack>
    </PageSection>
  );
}
