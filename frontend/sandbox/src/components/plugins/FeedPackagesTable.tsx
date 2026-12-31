'use client';

import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Table, pixel, proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { useTableDensity } from '@/hooks/use-table-density';
import {
  feedActionKey,
  resolveFeedVersionAction,
  type FeedVersionActionPlan,
} from '@/lib/plugins/feed-package-actions';
import type { FeedPackage } from '@/lib/api/schemas';
import { FeedPackageIcon } from '@/components/plugins/FeedPackageIcon';
import { FeedPackageStatus } from '@/components/plugins/FeedPackageStatus';

/** 包动作属性 */
interface FeedPackageActionProps {
  /** 源里的插件包 */
  item: FeedPackage;
  /** 能否安装 */
  canInstall: boolean;
  /** 能否升级 */
  canUpgrade: boolean;
  /** 正在处理的版本键 */
  busyKey: string | null;
  /** 是否展示空占位 */
  showDash: boolean;
  /** 执行动作 */
  onAction: (item: FeedPackage, version: string, plan: FeedVersionActionPlan) => void;
}

/** 包安装或升级按钮 */
function FeedPackageAction({ item, canInstall, canUpgrade, busyKey, showDash, onAction }: FeedPackageActionProps) {
  const t = useTranslations('plugins.sources');
  const plan = resolveFeedVersionAction(item, item.latestVersion);
  const canAct = plan !== null && (item.installed ? canUpgrade : canInstall);
  if (!canAct) {
    return showDash ? (
      <Text type="supporting" color="secondary">
        —
      </Text>
    ) : null;
  }

  const busy = busyKey === feedActionKey(item.sourceId, item.pluginId, item.latestVersion);
  return (
    <Button
      label={t(plan.labelKey)}
      variant="primary"
      size="sm"
      isLoading={busy}
      isDisabled={busyKey !== null}
      onClick={() => onAction(item, item.latestVersion, plan)}
    />
  );
}

/** 包列表桌面表格属性 */
export interface FeedPackagesTableProps {
  /** 源里的插件包 */
  packages: FeedPackage[];
  /** 能否安装 */
  canInstall: boolean;
  /** 能否升级 */
  canUpgrade: boolean;
  /** 正在处理的版本键 */
  busyKey: string | null;
  /** 打开详情 */
  onSelect: (item: FeedPackage) => void;
  /** 执行动作 */
  onAction: (item: FeedPackage, version: string, plan: FeedVersionActionPlan) => void;
}

/** 包列表桌面表格 */
export function FeedPackagesTable({
  packages,
  canInstall,
  canUpgrade,
  busyKey,
  onSelect,
  onAction,
}: FeedPackagesTableProps) {
  const t = useTranslations('plugins.sources');
  const common = useTranslations('common');
  const density = useTableDensity();
  return (
    <Table
      data={packages as (FeedPackage & Record<string, unknown>)[]}
      idKey={(row) => row.sourceId + ':' + row.pluginId}
      density={density}
      hasHover
      textOverflow="truncate"
      columns={[
        {
          key: 'plugin',
          header: t('tablePlugin'),
          width: proportional(2),
          renderCell: (row) => (
            <HStack gap={2} vAlign="center">
              <FeedPackageIcon
                sourceId={row.sourceId}
                pluginId={row.pluginId}
                version={row.latestVersion}
                hasIcon={row.hasIcon}
                size={32}
              />
              <VStack gap={0.5} hAlign="start">
                <Link onClick={() => onSelect(row)} type="body" weight="medium" color="primary" maxLines={1}>
                  {row.name}
                </Link>
                <Text type="supporting" color="secondary" maxLines={1}>
                  {row.pluginId} · {row.latestVersion}
                </Text>
              </VStack>
            </HStack>
          ),
        },
        {
          key: 'source',
          header: t('tableSource'),
          width: pixel(160),
          renderCell: (row) => <Token size="sm" label={row.sourceName} />,
        },
        {
          key: 'status',
          header: t('tableStatus'),
          width: pixel(180),
          renderCell: (row) => <FeedPackageStatus item={row} />,
        },
        {
          key: 'actions',
          header: common('actions'),
          width: pixel(110),
          renderCell: (row) => (
            <FeedPackageAction
              item={row}
              canInstall={canInstall}
              canUpgrade={canUpgrade}
              busyKey={busyKey}
              showDash
              onAction={onAction}
            />
          ),
        },
      ]}
    />
  );
}

/** 包列表窄屏列表属性 */
export interface FeedPackagesListProps {
  /** 源里的插件包 */
  packages: FeedPackage[];
  /** 能否安装 */
  canInstall: boolean;
  /** 能否升级 */
  canUpgrade: boolean;
  /** 正在处理的版本键 */
  busyKey: string | null;
  /** 打开详情 */
  onSelect: (item: FeedPackage) => void;
  /** 执行动作 */
  onAction: (item: FeedPackage, version: string, plan: FeedVersionActionPlan) => void;
}

/** 包列表窄屏列表 */
export function FeedPackagesList({
  packages,
  canInstall,
  canUpgrade,
  busyKey,
  onSelect,
  onAction,
}: FeedPackagesListProps) {
  const density = useTableDensity();
  return (
    <List hasDividers density={density}>
      {packages.map((item) => (
        <ListItem
          key={item.sourceId + ':' + item.pluginId}
          startContent={
            <FeedPackageIcon
              sourceId={item.sourceId}
              pluginId={item.pluginId}
              version={item.latestVersion}
              hasIcon={item.hasIcon}
              size={32}
            />
          }
          label={
            <HStack as="span" gap={1} vAlign="center" hAlign="start">
              <Link onClick={() => onSelect(item)} type="body" weight="medium" color="primary" maxLines={1}>
                {item.name}
              </Link>
            </HStack>
          }
          description={
            <VStack gap={1}>
              {item.description !== null ? (
                <Text type="supporting" color="secondary" maxLines={2}>
                  {item.description}
                </Text>
              ) : null}
              <HStack gap={1.5} vAlign="center" wrap="wrap">
                <Token size="sm" label={item.sourceName} />
                <Text type="supporting" color="secondary" maxLines={1}>
                  {item.pluginId} · {item.latestVersion}
                </Text>
              </HStack>
              <FeedPackageStatus item={item} />
            </VStack>
          }
          endContent={
            <FeedPackageAction
              item={item}
              canInstall={canInstall}
              canUpgrade={canUpgrade}
              busyKey={busyKey}
              showDash={false}
              onAction={onAction}
            />
          }
        />
      ))}
    </List>
  );
}
