'use client';

import { List } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { PluginRowItem } from '@/components/plugins/PluginRowItem';
import { PluginRowActionMenu, type PluginRowAction } from '@/components/plugins/PluginRowActions';
import type { PluginRow } from '@/lib/api/schemas';

/** 插件列表形态属性 */
export interface PluginsMobileListProps {
  /** 筛选后的插件行 */
  rows: PluginRow[];
  /** 打开插件详情 */
  onSelect: (pluginId: string) => void;
  /** 行内动作回调 */
  onRowAction: (plugin: PluginRow, action: PluginRowAction) => void;
  /** 当前选中插件的标识 */
  selectedId: string | null;
  /** 等待重启生效的插件标识 */
  pendingRestartIds: ReadonlySet<string>;
}

/** 插件列表形态 */
export function PluginsMobileList({
  rows,
  onSelect,
  onRowAction,
  selectedId,
  pendingRestartIds,
}: PluginsMobileListProps) {
  return (
    <VStack gap={3} width="100%">
      <List hasDividers density="balanced">
        {rows.map((plugin) => (
          <PluginRowItem
            key={plugin.pluginId}
            plugin={plugin}
            isSelected={plugin.pluginId === selectedId}
            onSelect={() => onSelect(plugin.pluginId)}
            rowActions={
              <PluginRowActionMenu
                plugin={plugin}
                pendingRestart={pendingRestartIds.has(plugin.pluginId)}
                onAction={(action) => (action === 'view' ? onSelect(plugin.pluginId) : onRowAction(plugin, action))}
              />
            }
          />
        ))}
      </List>
    </VStack>
  );
}
