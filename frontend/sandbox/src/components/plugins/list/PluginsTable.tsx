'use client';

import { useMemo, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import {
  Table,
  pixel,
  proportional,
  useTableRowsVirtualization,
  type TableColumn,
  type TableDensity,
  type TablePlugin,
} from '@astryxdesign/core/Table';
import { useTableDensity } from '@/hooks/use-table-density';
import { usePluginSlotLabel, usePluginStateLabel } from '@/hooks/use-enum-label';
import { pluginStateDotTone } from '@/lib/status-tone';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PluginIdentityCell } from '@/components/plugins/PluginRowItem';
import { PluginRowActionMenu, type PluginRowAction } from '@/components/plugins/PluginRowActions';
import type { PluginRow } from '@/lib/api/schemas';

/** 表格行 */
type PluginTableRow = PluginRow & Record<string, unknown>;

/** 达到该行数才启用窗口化 */
const VIRTUALIZE_FROM = 50;

/** 各密度下的单行估算高度（像素） */
const ROW_HEIGHTS: Record<TableDensity, number> = {
  compact: 48,
  balanced: 56,
  spacious: 64,
};

/** 插件桌面表格属性 */
export interface PluginsTableProps {
  /** 筛选后的插件行 */
  rows: PluginRow[];
  /** 行内动作回调 */
  onRowAction: (plugin: PluginRow, action: PluginRowAction) => void;
  /** 打开插件详情 */
  onSelect: (pluginId: string) => void;
  /** 等待重启生效的插件标识 */
  pendingRestartIds: ReadonlySet<string>;
  /** 无数据时的占位内容 */
  empty: ReactNode;
}

/** 插件桌面表格 */
export function PluginsTable({ rows, onRowAction, onSelect, pendingRestartIds, empty }: PluginsTableProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const stateLabel = usePluginStateLabel();
  const slotLabel = usePluginSlotLabel();
  const density = useTableDensity();
  const rowHeight = ROW_HEIGHTS[density];
  const virtualization = useTableRowsVirtualization({ rowHeight, initialViewportHeight: 480 });
  const isLong = rows.length >= VIRTUALIZE_FROM;
  const plugins = useMemo<Record<string, TablePlugin<PluginTableRow>>>(
    () => ({
      rowClick: {
        rowModel: 'flat',
        transformBodyRow: (props, item) => {
          const existingClick = props.htmlProps.onClick;
          return {
            ...props,
            htmlProps: {
              ...props.htmlProps,
              onClick: (event) => {
                existingClick?.(event);
                if (event.defaultPrevented) return;
                const target = event.target;
                if (
                  target instanceof Element &&
                  target.closest('a, button, input, select, textarea, [role="menu"], [role="menuitem"]') !== null
                ) {
                  return;
                }
                onSelect(item.pluginId);
              },
            },
          };
        },
      },
    }),
    [onSelect],
  );

  const columns: TableColumn<PluginTableRow>[] = [
    {
      key: 'name',
      header: t('table.plugin'),
      width: proportional(2),
      renderCell: (row) => <PluginIdentityCell plugin={row} onSelect={() => onSelect(row.pluginId)} />,
    },
    {
      key: 'state',
      header: t('table.state'),
      width: pixel(132),
      renderCell: (row) => <StatusLabel label={stateLabel(row.state)} tone={pluginStateDotTone(row.state)} />,
    },
    {
      key: 'source',
      header: t('table.source'),
      width: pixel(110),
      renderCell: (row) => (
        <Text type="supporting" maxLines={1}>
          {row.source === 'developer' ? t('sourceDeveloper') : t('sourceInstalled')}
        </Text>
      ),
    },
    {
      key: 'slot',
      header: t('table.slot'),
      width: pixel(120),
      renderCell: (row) => (
        <Text type="supporting" maxLines={1}>
          {slotLabel(row.slot)}
        </Text>
      ),
    },
    {
      key: 'publicPath',
      header: t('publicPath'),
      width: pixel(190),
      renderCell: (row) =>
        row.publicPath == null || row.publicPath.length === 0 ? (
          <Text type="supporting" color="secondary">
            —
          </Text>
        ) : (
          <Link href={row.publicPath} isExternalLink maxLines={1} newTabLabel={common('openInNewTab')}>
            {row.publicPath}
          </Link>
        ),
    },
    {
      key: 'actions',
      header: t('table.actions'),
      width: pixel(64),
      renderCell: (row) => (
        <PluginRowActionMenu
          plugin={row}
          pendingRestart={pendingRestartIds.has(row.pluginId)}
          onAction={(action) => onRowAction(row, action)}
        />
      ),
    },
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
      plugins={plugins}
      virtualization={isLong ? virtualization : undefined}
    />
  );

  return (
    <Card padding={5}>
      {isLong ? (
        <VStack height="max(360px, calc(100vh - 320px))" width="100%">
          {table}
        </VStack>
      ) : (
        <VStack width="100%">{table}</VStack>
      )}
    </Card>
  );
}
