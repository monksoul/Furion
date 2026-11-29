'use client';

import { useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ChevronRight, Package } from 'lucide-react';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { ListItem } from '@astryxdesign/core/List';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { StatusLabel } from '@/components/common/StatusLabel';
import { usePluginStateLabel } from '@/hooks/use-enum-label';
import { pluginStateDotTone } from '@/lib/status-tone';
import { pluginIconTile } from '@/components/plugins/plugin-icon.stylex';
import type { PluginRow } from '@/lib/api/schemas';

/** 插件图标属性。 */
export interface PluginIconProps {
  /** 清单声明的图标地址；null 时使用通用图标。 */
  iconUrl: string | null;
  /** 图标边长像素，默认 32。 */
  size?: 32 | 40;
}

/**
 * 插件图标
 *
 * 图标地址来自插件清单，属于外部数据；加载失败时回退通用图标。
 */
export function PluginIcon({ iconUrl, size = 32 }: PluginIconProps) {
  const [failed, setFailed] = useState(false);
  const showImage = iconUrl !== null && !failed;
  return (
    <HStack width={size} height={size} vAlign="center" justify="center" xstyle={pluginIconTile}>
      {showImage ? (
        <img
          src={iconUrl}
          alt=""
          width={size}
          height={size}
          loading="lazy"
          decoding="async"
          referrerPolicy="no-referrer"
          onError={() => setFailed(true)}
        />
      ) : (
        <Icon icon={Package} size={size === 40 ? 'lg' : 'sm'} color="secondary" />
      )}
    </HStack>
  );
}

/** 插件身份单元格属性。 */
export interface PluginIdentityCellProps {
  /** 列表行数据。 */
  plugin: PluginRow;
}

/** 插件身份单元格：图标、名称、系统或开发来源标记、标识与版本。 */
export function PluginIdentityCell({ plugin }: PluginIdentityCellProps) {
  const t = useTranslations('plugins');
  return (
    <HStack gap={2} vAlign="center">
      <PluginIcon iconUrl={plugin.iconUrl} />
      <VStack gap={0.5}>
        <HStack gap={1.5} vAlign="center" wrap="wrap">
          <Text type="body" weight="medium" maxLines={1}>{plugin.name}</Text>
          {plugin.system ? <Token size="sm" label={t('systemBadge')} /> : null}
          {plugin.source === 'developer' ? <Token size="sm" label={t('developerBadge')} /> : null}
        </HStack>
        <Text type="supporting" color="secondary" maxLines={1}>
          {plugin.pluginId} · {plugin.version}
        </Text>
      </VStack>
    </HStack>
  );
}

/** 插件行属性。 */
export interface PluginRowItemProps {
  /** 列表行数据。 */
  plugin: PluginRow;
  /** 打开该插件详情。 */
  onSelect: () => void;
  /** 行内动作菜单节点；行单击仍进入详情，菜单点击不冒泡。 */
  rowActions?: ReactNode;
  /** 是否为当前选中项，默认 false。 */
  isSelected?: boolean;
}

/** 插件行：图标、名称、状态、行内动作与进入箭头；双栏左栏常驻时高亮选中项。 */
export function PluginRowItem({ plugin, onSelect, rowActions, isSelected = false }: PluginRowItemProps) {
  const t = useTranslations('plugins');
  const stateLabel = usePluginStateLabel();
  const state = stateLabel(plugin.state);
  return (
    <ListItem
      isSelected={isSelected}
      startContent={<PluginIcon iconUrl={plugin.iconUrl} />}
      label={
        <HStack as="span" gap={1.5} vAlign="center" wrap="wrap">
          <Text type="body" weight="medium" maxLines={1}>{plugin.name}</Text>
          {plugin.system ? <Token size="sm" label={t('systemBadge')} /> : null}
        </HStack>
      }
      description={
        <Text type="supporting" color="secondary" maxLines={1}>
          {plugin.pluginId} · {plugin.version}
        </Text>
      }
      endContent={
        <HStack as="span" gap={2} vAlign="center">
          {rowActions}
          <StatusLabel label={state} tone={pluginStateDotTone(plugin.state)} />
          <Icon icon={ChevronRight} size="sm" color="secondary" />
        </HStack>
      }
      onClick={onSelect}
    />
  );
}
