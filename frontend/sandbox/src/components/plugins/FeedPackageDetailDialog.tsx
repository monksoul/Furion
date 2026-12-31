'use client';

import { useLocale, useTranslations } from 'next-intl';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { formatDateTime } from '@/lib/format';
import { formatBytes } from '@/lib/host-monitor';
import {
  feedActionKey,
  resolveFeedVersionAction,
  type FeedVersionActionPlan,
} from '@/lib/plugins/feed-package-actions';
import type { FeedPackage } from '@/lib/api/schemas';
import { AppDialog } from '@/components/common/AppDialog';
import { CopyButton } from '@/components/common/CopyButton';
import { ExternalText } from '@/components/common/ExternalText';
import { StatusLabel } from '@/components/common/StatusLabel';
import { FeedPackageIcon } from '@/components/plugins/FeedPackageIcon';
import { FeedPackageStatus } from '@/components/plugins/FeedPackageStatus';

/** 源包详情对话框属性 */
export interface FeedPackageDetailDialogProps {
  /** 当前查看的源包，空时关闭 */
  item: FeedPackage | null;
  /** 当前账号能否安装 */
  canInstall: boolean;
  /** 当前账号能否升级 */
  canUpgrade: boolean;
  /** 正在处理的版本键 */
  busyKey: string | null;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 安装或升级指定版本 */
  onAction: (item: FeedPackage, version: string, plan: FeedVersionActionPlan) => void;
}

/** 源包详情对话框 */
export function FeedPackageDetailDialog({
  item,
  canInstall,
  canUpgrade,
  busyKey,
  onOpenChange,
  onAction,
}: FeedPackageDetailDialogProps) {
  const t = useTranslations('plugins.sources');
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const locale = useLocale();

  const hasMetadata =
    item !== null &&
    (item.tags.length > 0 ||
      item.author !== null ||
      item.company !== null ||
      item.license !== null ||
      item.homepage !== null ||
      item.repository !== null);

  return (
    <AppDialog
      isOpen={item !== null}
      onOpenChange={onOpenChange}
      title={item?.name ?? ''}
      subtitle={item === null ? undefined : t('detailSubtitle', { pluginId: item.pluginId, source: item.sourceName })}
      startContent={
        item === null ? undefined : (
          <FeedPackageIcon
            sourceId={item.sourceId}
            pluginId={item.pluginId}
            version={item.latestVersion}
            hasIcon={item.hasIcon}
            size={40}
          />
        )
      }
      size="detail"
    >
      {item === null ? null : (
        <VStack gap={4} width="100%">
          <FeedPackageStatus item={item} />
          {item.description !== null ? <Text type="body">{item.description}</Text> : null}
          {hasMetadata ? (
            <MetadataList columns={1} label={{ position: 'start' }}>
              {item.tags.length > 0 ? (
                <MetadataListItem label={pluginsT('tags')}>
                  <HStack gap={1} wrap="wrap">
                    {item.tags.map((tag) => (
                      <Badge key={tag} variant="neutral" label={tag} />
                    ))}
                  </HStack>
                </MetadataListItem>
              ) : null}
              {item.author !== null ? (
                <MetadataListItem label={pluginsT('author')}>
                  <Text type="body" maxLines={1}>
                    {item.author}
                  </Text>
                </MetadataListItem>
              ) : null}
              {item.company !== null ? (
                <MetadataListItem label={pluginsT('company')}>
                  <Text type="body" maxLines={1}>
                    {item.company}
                  </Text>
                </MetadataListItem>
              ) : null}
              {item.license !== null ? (
                <MetadataListItem label={pluginsT('license')}>
                  <Text type="body" maxLines={1}>
                    {item.license}
                  </Text>
                </MetadataListItem>
              ) : null}
              {item.homepage !== null ? (
                <MetadataListItem label={pluginsT('homepage')}>
                  <ExternalText value={item.homepage} newTabLabel={common('openInNewTab')} />
                </MetadataListItem>
              ) : null}
              {item.repository !== null ? (
                <MetadataListItem label={pluginsT('repository')}>
                  <ExternalText value={item.repository} newTabLabel={common('openInNewTab')} />
                </MetadataListItem>
              ) : null}
            </MetadataList>
          ) : null}
          <VStack gap={2} width="100%">
            <Heading level={3} accessibilityLevel={2}>
              {t('versionsTitle')}
            </Heading>
            <List hasDividers density="compact">
              {item.versions.map((version) => {
                const plan = version.yanked ? null : resolveFeedVersionAction(item, version.version);
                const canAct = plan !== null && (plan.mode === 'install' ? canInstall : canUpgrade);
                const busy = busyKey === feedActionKey(item.sourceId, item.pluginId, version.version);
                const current = item.installedVersion === version.version;
                const latest = version.version === item.latestVersion;
                return (
                  <ListItem
                    key={version.version}
                    label={
                      <HStack as="span" gap={1.5} vAlign="center" wrap="wrap">
                        <Token size="sm" label={version.version} />
                        {latest ? <Token size="sm" label={t('latestTag')} /> : null}
                        {current ? <StatusLabel label={t('currentVersion')} tone="success" /> : null}
                        {version.yanked ? <StatusLabel label={t('yanked')} tone="warning" /> : null}
                      </HStack>
                    }
                    description={
                      <VStack gap={1}>
                        <HStack gap={2} vAlign="center" wrap="wrap">
                          {version.publishedAtUtc !== null ? (
                            <Text type="supporting" color="secondary">
                              {formatDateTime(version.publishedAtUtc, locale)}
                            </Text>
                          ) : null}
                          {version.sizeBytes > 0 ? (
                            <Text type="supporting" color="secondary">
                              {formatBytes(version.sizeBytes, locale)}
                            </Text>
                          ) : null}
                          {version.targetFurionVersion !== null ? (
                            <Text type="supporting" color="secondary">
                              {t('targetFurion', { version: version.targetFurionVersion })}
                            </Text>
                          ) : null}
                          {version.signed ? (
                            <Text type="supporting" color="secondary">
                              {version.signer !== null ? t('signedBy', { signer: version.signer }) : t('signed')}
                            </Text>
                          ) : null}
                        </HStack>
                        {version.sha256 !== null ? (
                          <HStack gap={1} vAlign="center" wrap="wrap">
                            <Text type="supporting" color="secondary">
                              {t('digestLabel')}
                            </Text>
                            <Text type="code" maxLines={1}>
                              {version.sha256.slice(0, 16)}…
                            </Text>
                            <CopyButton text={version.sha256} label={t('copyDigest')} />
                          </HStack>
                        ) : null}
                      </VStack>
                    }
                    endContent={
                      plan !== null && canAct ? (
                        <Button
                          label={t(plan.labelKey)}
                          variant="primary"
                          size="sm"
                          isLoading={busy}
                          isDisabled={busyKey !== null}
                          onClick={() => onAction(item, version.version, plan)}
                        />
                      ) : undefined
                    }
                  />
                );
              })}
            </List>
          </VStack>
        </VStack>
      )}
    </AppDialog>
  );
}
