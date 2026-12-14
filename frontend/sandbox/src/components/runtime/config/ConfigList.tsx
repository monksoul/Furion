'use client';

import { useTranslations } from 'next-intl';
import { Token } from '@astryxdesign/core/Token';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack } from '@astryxdesign/core/HStack';
import { Table, pixel, type TableColumn } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useTableDensity } from '@/hooks/use-table-density';
import type { SettingsEntry } from '@/lib/api/schemas';
import type { ConfigRow } from '@/components/runtime/config/config-model';

/** 机密值的固定掩码 */
const SECRET_MASK = '••••••••';

/** 配置表格与列表属性 */
export interface ConfigListProps {
  /** 已筛选的表格行 */
  rows: ConfigRow[];
  /** 是否桌面宽度 */
  desktop: boolean;
  /** 是否有写入权限 */
  canManage: boolean;
  /** 打开写入对话框 */
  onEdit: (entry: SettingsEntry) => void;
}

/** 配置条目表格与列表 */
export function ConfigList({ rows, desktop, canManage, onEdit }: ConfigListProps) {
  const t = useTranslations('runtime');
  const common = useTranslations('common');
  const density = useTableDensity();
  const isConfigured = (row: ConfigRow): boolean => row.entry.isConfigured !== false;
  const valueText = (row: ConfigRow): string =>
    row.isSecret ? (isConfigured(row) ? SECRET_MASK : t('secretNotConfigured')) : (row.value ?? '—');

  const columns: TableColumn<ConfigRow>[] = [
    { key: 'key', header: t('key'), renderCell: (row) => <Code>{row.key}</Code> },
    {
      key: 'value',
      header: t('value'),
      renderCell: (row) =>
        row.isSecret ? (
          <Text type="supporting">{isConfigured(row) ? SECRET_MASK : t('secretNotConfigured')}</Text>
        ) : (
          <Text maxLines={1}>{row.value === null ? '—' : row.value}</Text>
        ),
    },
    {
      key: 'provider',
      header: t('provider'),
      width: pixel(200),
      renderCell: (row) => (
        <VStack gap={1}>
          <Text type="supporting" maxLines={1}>
            {row.provider}
          </Text>
          {row.entry.isOverridden ? (
            <Token size="sm" color="yellow" label={t('overridden')} description={t('overriddenHint')} />
          ) : null}
        </VStack>
      ),
    },
    {
      key: 'origin',
      header: t('origin'),
      width: pixel(220),
      renderCell: (row) => (
        <Text type="supporting" maxLines={1}>
          {row.entry.origin === null || row.entry.origin === undefined || row.entry.origin.length === 0
            ? '—'
            : row.entry.origin}
        </Text>
      ),
    },
    {
      key: 'secret',
      header: t('secret'),
      width: pixel(90),
      renderCell: (row) => (row.isSecret ? <Token size="sm" color="yellow" label={t('secret')} /> : '—'),
    },
    {
      key: 'actions',
      header: common('actions'),
      width: pixel(110),
      renderCell: (row) => (
        <Button label={t('edit')} variant="ghost" size="sm" isDisabled={!canManage} onClick={() => onEdit(row.entry)} />
      ),
    },
  ];

  if (desktop) {
    return (
      <Table
        data={rows}
        idKey="id"
        density={density}
        dividers="rows"
        hasHover
        textOverflow="truncate"
        columns={columns}
      />
    );
  }

  return (
    <List hasDividers density={density}>
      {rows.map((row) => (
        <ListItem
          key={row.id}
          label={
            <Text type="code" maxLines={1}>
              {row.key}
            </Text>
          }
          description={
            <VStack gap={1}>
              <HStack gap={1} vAlign="center" wrap="wrap">
                <Text type="supporting" color="secondary">
                  {t('value')}
                </Text>
                <Text maxLines={2}>{valueText(row)}</Text>
              </HStack>
              <HStack gap={2} vAlign="center" justify="between" wrap="wrap" width="100%">
                <Text type="supporting" color="secondary" maxLines={1}>
                  {t('provider')}: {row.provider}
                </Text>
                <Button
                  label={t('edit')}
                  variant="ghost"
                  size="sm"
                  isDisabled={!canManage}
                  onClick={() => onEdit(row.entry)}
                />
              </HStack>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Text type="supporting" color="secondary" maxLines={1}>
                  {t('origin')}:{' '}
                  {row.entry.origin === null || row.entry.origin === undefined || row.entry.origin.length === 0
                    ? '—'
                    : row.entry.origin}
                </Text>
                {row.entry.isOverridden ? (
                  <Token size="sm" color="yellow" label={t('overridden')} description={t('overriddenHint')} />
                ) : null}
              </HStack>
            </VStack>
          }
          startContent={row.isSecret ? <Token size="sm" color="yellow" label={t('secret')} /> : undefined}
        />
      ))}
    </List>
  );
}
