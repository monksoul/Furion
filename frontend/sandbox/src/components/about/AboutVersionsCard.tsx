'use client';

import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { Card } from '@astryxdesign/core/Card';
import { Code } from '@astryxdesign/core/Code';
import { Divider } from '@astryxdesign/core/Divider';
import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { useBootstrap } from '@/lib/api/hooks';
import { formatVersion } from '@/lib/format';
import { SANDBOX_VERSION } from '@/lib/version';
import { useSession } from '@/stores/session';

/** 空文本占位符。 */
const EMPTY_TEXT = '—';

/**
 * 版本信息卡
 *
 * 宿主版本与管理前缀来自 GET /frontend，需要 plugins.view：缺权限时不发这次注定 403 的请求，
 * 改为说明原因；加载、后台刷新、错误重试与无权限说明都由异步区块承接。
 * 控制台版本是构建期常量，始终展示，四种状态下都不依赖远端载荷。
 * 卡片只呈现公开版本与前缀，不显示安装路径、程序集位置等内部信息。
 */
export function AboutVersionsCard() {
  const t = useTranslations('about');
  const runtimeT = useTranslations('runtime');
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const bootstrap = useBootstrap({ enabled: canPlugins });

  return (
    <Card padding={5}>
      <VStack gap={4}>
        <VStack gap={1}>
          <Heading level={2}>{t('versions')}</Heading>
          <Text type="supporting" color="secondary">{t('versionsDescription')}</Text>
        </VStack>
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
    </Card>
  );
}
