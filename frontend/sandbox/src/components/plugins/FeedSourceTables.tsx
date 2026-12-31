'use client';

import { useTranslations } from 'next-intl';
import { Pencil, Trash2 } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { List, ListItem } from '@astryxdesign/core/List';
import { Table, pixel, proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { useTableDensity } from '@/hooks/use-table-density';
import type { FeedSource } from '@/lib/api/schemas';
import { StatusLabel } from '@/components/common/StatusLabel';

/** 源行操作属性 */
interface FeedSourceActionsProps {
  /** 能否管理源 */
  canManage: boolean;
  /** 编辑源 */
  onEdit: () => void;
  /** 移除源 */
  onDelete: () => void;
}

/** 源行编辑与移除按钮 */
function FeedSourceActions({ canManage, onEdit, onDelete }: FeedSourceActionsProps) {
  const t = useTranslations('plugins.sources');
  if (!canManage) {
    return (
      <Text type="supporting" color="secondary">
        —
      </Text>
    );
  }
  return (
    <HStack gap={1} vAlign="center" wrap="nowrap">
      <Button label={t('edit')} variant="ghost" size="sm" onClick={onEdit} />
      <Button label={t('delete')} variant="ghost" size="sm" onClick={onDelete} />
    </HStack>
  );
}

/** 源桌面表格属性 */
export interface FeedSourcesTableProps {
  /** 全部源 */
  sources: FeedSource[];
  /** 能否管理源 */
  canManage: boolean;
  /** 编辑源 */
  onEdit: (source: FeedSource) => void;
  /** 移除源 */
  onDelete: (source: FeedSource) => void;
}

/** 源桌面表格 */
export function FeedSourcesTable({ sources, canManage, onEdit, onDelete }: FeedSourcesTableProps) {
  const t = useTranslations('plugins.sources');
  const common = useTranslations('common');
  const density = useTableDensity();
  return (
    <Table
      data={sources as (FeedSource & Record<string, unknown>)[]}
      idKey="id"
      density={density}
      hasHover
      textOverflow="truncate"
      columns={[
        {
          key: 'name',
          header: t('nameLabel'),
          width: proportional(1),
          renderCell: (row) => (
            <Text type="body" weight="medium" maxLines={1}>
              {row.name}
            </Text>
          ),
        },
        {
          key: 'location',
          header: t('locationLabel'),
          width: proportional(2),
          renderCell: (row) => (
            <Text type="supporting" color="secondary" maxLines={1}>
              {row.location}
            </Text>
          ),
        },
        {
          key: 'kind',
          header: t('tableKind'),
          width: pixel(120),
          renderCell: (row) => <Token size="sm" label={row.kind === 'http' ? t('kindHttp') : t('kindLocal')} />,
        },
        {
          key: 'status',
          header: t('tableStatus'),
          width: pixel(110),
          renderCell: (row) => (
            <StatusLabel
              label={row.enabled ? t('enabled') : t('disabled')}
              tone={row.enabled ? 'success' : 'neutral'}
            />
          ),
        },
        {
          key: 'actions',
          header: common('actions'),
          width: pixel(140),
          renderCell: (row) => (
            <FeedSourceActions canManage={canManage} onEdit={() => onEdit(row)} onDelete={() => onDelete(row)} />
          ),
        },
      ]}
    />
  );
}

/** 源窄屏列表属性 */
export interface FeedSourcesListProps {
  /** 全部源 */
  sources: FeedSource[];
  /** 能否管理源 */
  canManage: boolean;
  /** 编辑源 */
  onEdit: (source: FeedSource) => void;
  /** 移除源 */
  onDelete: (source: FeedSource) => void;
}

/** 源窄屏列表 */
export function FeedSourcesList({ sources, canManage, onEdit, onDelete }: FeedSourcesListProps) {
  const t = useTranslations('plugins.sources');
  const density = useTableDensity();
  return (
    <List hasDividers density={density}>
      {sources.map((source) => (
        <ListItem
          key={source.id}
          label={
            <Text type="body" weight="medium" maxLines={1}>
              {source.name}
            </Text>
          }
          description={
            <VStack gap={1}>
              <Text type="supporting" color="secondary" maxLines={2}>
                {source.location}
              </Text>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Token size="sm" label={source.kind === 'http' ? t('kindHttp') : t('kindLocal')} />
                <StatusLabel
                  label={source.enabled ? t('enabled') : t('disabled')}
                  tone={source.enabled ? 'success' : 'neutral'}
                />
              </HStack>
            </VStack>
          }
          endContent={
            canManage ? (
              <HStack gap={1} vAlign="center">
                <IconButton
                  label={t('edit')}
                  tooltip={t('edit')}
                  variant="ghost"
                  size="sm"
                  icon={<Icon icon={Pencil} size="sm" />}
                  onClick={() => onEdit(source)}
                />
                <IconButton
                  label={t('delete')}
                  tooltip={t('delete')}
                  variant="ghost"
                  size="sm"
                  icon={<Icon icon={Trash2} size="sm" />}
                  onClick={() => onDelete(source)}
                />
              </HStack>
            ) : undefined
          }
        />
      ))}
    </List>
  );
}
