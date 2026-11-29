'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { Table, pixel, proportional, useTableRowsVirtualization, type TableColumn, type TableDensity } from '@astryxdesign/core/Table';
import { useTableDensity } from '@/hooks/use-table-density';
import { usePluginSlotLabel, usePluginStateLabel } from '@/hooks/use-enum-label';
import { pluginStateDotTone } from '@/lib/status-tone';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PluginIdentityCell } from '@/components/plugins/PluginRowItem';
import { PluginRowActionMenu, type PluginRowAction } from '@/components/plugins/PluginRowActions';
import type { PluginRow } from '@/lib/api/schemas';

/** 表格行需要同时满足 Record 约束。 */
type PluginTableRow = PluginRow & Record<string, unknown>;

/** 达到该行数才启用窗口化，短列表保持页面自然高度。 */
const VIRTUALIZE_FROM = 50;

/** 各密度下估算的单行总高，含内边距；供窗口化规划首屏。 */
const ROW_HEIGHTS: Record<TableDensity, number> = {
  compact: 48,
  balanced: 56,
  spacious: 64
};

/** 插件桌面表格属性。 */
export interface PluginsTableProps {
  /** 当前筛选后的插件行。 */
  rows: PluginRow[];
  /** 行内动作回调，包含进入详情。 */
  onRowAction: (plugin: PluginRow, action: PluginRowAction) => void;
  /** 表格数据为空时的占位；与四态空态使用同一个节点。 */
  empty: ReactNode;
}

/**
 * 插件桌面表格
 *
 * 整页形态的桌面端使用；双栏左栏与窄屏改用列表。每行末尾是行内动作菜单。
 * 后端返回全量列表且行数较多时启用官方行窗口化，由表格父容器定高，
 * 表头保持可见、行滚动只在表格内部发生。
 */
export function PluginsTable({ rows, onRowAction, empty }: PluginsTableProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const stateLabel = usePluginStateLabel();
  const slotLabel = usePluginSlotLabel();
  const density = useTableDensity();
  const rowHeight = ROW_HEIGHTS[density];
  const virtualization = useTableRowsVirtualization({ rowHeight, initialViewportHeight: 480 });
  const isLong = rows.length >= VIRTUALIZE_FROM;

  const columns: TableColumn<PluginTableRow>[] = [
    {
      key: 'name',
      header: t('table.plugin'),
      width: proportional(2),
      renderCell: (row) => <PluginIdentityCell plugin={row} />
    },
    {
      key: 'state',
      header: t('table.state'),
      width: pixel(132),
      renderCell: (row) => (
        <StatusLabel label={stateLabel(row.state)} tone={pluginStateDotTone(row.state)} />
      )
    },
    {
      key: 'source',
      header: t('table.source'),
      width: pixel(110),
      renderCell: (row) => (
        <Text type="supporting" maxLines={1}>
          {row.source === 'developer' ? t('sourceDeveloper') : t('sourceInstalled')}
        </Text>
      )
    },
    {
      key: 'slot',
      header: t('table.slot'),
      width: pixel(120),
      renderCell: (row) => <Text type="supporting" maxLines={1}>{slotLabel(row.slot)}</Text>
    },
    {
      key: 'publicPath',
      header: t('publicPath'),
      width: pixel(190),
      renderCell: (row) => row.publicPath == null || row.publicPath.length === 0
        ? <Text type="supporting" color="secondary">—</Text>
        : <Link href={row.publicPath} isExternalLink maxLines={1} newTabLabel={common('openInNewTab')}>{row.publicPath}</Link>
    },
    {
      key: 'actions',
      header: t('table.actions'),
      width: pixel(64),
      renderCell: (row) => (
        <PluginRowActionMenu plugin={row} onAction={(action) => onRowAction(row, action)} />
      )
    }
  ];

  const table = (
    <Table<PluginTableRow>
      data={rows as PluginTableRow[]}
      columns={columns}
      idKey="pluginId"
      density={density}
      hasHover
      dividers="rows"
      textOverflow="truncate"
      emptyState={empty}
      virtualization={isLong ? virtualization : undefined}
    />
  );

  return (
    <Card padding={5}>
      {isLong ? (
        <VStack height="max(360px, calc(100vh - 320px))" width="100%">{table}</VStack>
      ) : (
        <VStack width="100%">{table}</VStack>
      )}
    </Card>
  );
}
