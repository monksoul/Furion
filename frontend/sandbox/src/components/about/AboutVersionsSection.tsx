'use client';

import { useTranslations } from 'next-intl';
import { Code } from '@astryxdesign/core/Code';
import { Divider } from '@astryxdesign/core/Divider';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { Banner } from '@astryxdesign/core/Banner';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageSection } from '@/components/common/PageSection';
import { useBootstrap } from '@/lib/api/hooks';
import { formatVersion } from '@/lib/format';
import { SANDBOX_VERSION } from '@/lib/version';
import { useSession } from '@/stores/session';

/** 空文本占位符 */
const EMPTY_TEXT = '—';

/** 版本信息区块，显示宿主版本、管理前缀与控制台版本 */
export function AboutVersionsSection() {
  const t = useTranslations('about');
  const runtimeT = useTranslations('runtime');
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const bootstrap = useBootstrap({ enabled: canPlugins });

  return (
    <PageSection title={t('versions')} description={t('versionsDescription')}>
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
        <Divider />
        <MetadataList columns={1} label={{ position: 'start' }}>
          <MetadataListItem label={t('sandboxVersion')}>
            <Code>{formatVersion(SANDBOX_VERSION)}</Code>
          </MetadataListItem>
        </MetadataList>
        <Text type="supporting" color="secondary">{t('versionsNote')}</Text>
      </VStack>
    </PageSection>
  );
}
