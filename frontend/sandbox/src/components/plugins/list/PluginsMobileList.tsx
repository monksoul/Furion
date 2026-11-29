'use client';

import { List } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { PluginRowItem } from '@/components/plugins/PluginRowItem';
import { PluginRowActionMenu, type PluginRowAction } from '@/components/plugins/PluginRowActions';
import type { PluginRow } from '@/lib/api/schemas';

/** 插件列表形态属性。 */
export interface PluginsMobileListProps {
  /** 当前筛选后的插件行。 */
  rows: PluginRow[];
  /** 打开插件详情。 */
  onSelect: (pluginId: string) => void;
  /** 行内动作回调，包含进入详情。 */
  onRowAction: (plugin: PluginRow, action: PluginRowAction) => void;
  /** 当前选中的插件标识；双栏左栏用于高亮。 */
  selectedId: string | null;
}

/**
 * 插件列表形态
 *
 * 窄屏整页与桌面双栏左栏共用：行高亮由调用方给出的选中项决定，
 * 页头与滚动由外层负责，这里不创建第二个滚动区。
 * 每行末尾保留行内动作菜单；菜单点击不冒泡到整行，行点击仍然进入详情。
 *
 * @param props 行数据、进入详情回调、行内动作与选中项
 */
export function PluginsMobileList({ rows, onSelect, onRowAction, selectedId }: PluginsMobileListProps) {
  return (
    <VStack gap={3} width="100%">
      <List hasDividers density="balanced">
        {rows.map((plugin) => (
          <PluginRowItem
            key={plugin.pluginId}
            plugin={plugin}
            isSelected={plugin.pluginId === selectedId}
            onSelect={() => onSelect(plugin.pluginId)}
            rowActions={(
              <PluginRowActionMenu
                plugin={plugin}
                onAction={(action) => action === 'view' ? onSelect(plugin.pluginId) : onRowAction(plugin, action)}
              />
            )}
          />
        ))}
      </List>
    </VStack>
  );
}
