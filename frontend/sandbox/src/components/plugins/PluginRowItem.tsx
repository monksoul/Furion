'use client';

import { type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ChevronRight, Package } from 'lucide-react';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { ListItem } from '@astryxdesign/core/List';
import { Link } from '@astryxdesign/core/Link';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { StatusLabel } from '@/components/common/StatusLabel';
import { usePluginStateLabel } from '@/hooks/use-enum-label';
import { usePluginIcon } from '@/hooks/use-plugin-icon';
import { pluginStateDotTone } from '@/lib/status-tone';
import type { PluginRow } from '@/lib/api/schemas';

/** 插件图标属性 */
export interface PluginIconProps {
  /** 图标地址 */
  iconUrl: string | null;
  /** 图标边长，默认 32 */
  size?: 16 | 20 | 24 | 32 | 40 | 48;
}

/** 插件图标 */
export function PluginIcon({ iconUrl, size = 32 }: PluginIconProps) {
  const source = usePluginIcon(iconUrl);
  const fallbackSize = size >= 40 ? 'lg' : size >= 24 ? 'md' : 'sm';
  return (
    <HStack width={size} height={size} vAlign="center" justify="center">
      {source !== null ? (
        <img
          src={source}
          alt=""
          width={size}
          height={size}
          loading="lazy"
          decoding="async"
          referrerPolicy="no-referrer"
        />
      ) : (
        <Icon icon={Package} size={fallbackSize} color="secondary" />
      )}
    </HStack>
  );
}

/** 插件身份单元格属性 */
export interface PluginIdentityCellProps {
  /** 列表行数据 */
  plugin: PluginRow;
  /** 打开插件详情 */
  onSelect?: () => void;
}

/** 插件身份单元格 */
export function PluginIdentityCell({ plugin, onSelect }: PluginIdentityCellProps) {
  const t = useTranslations('plugins');
  return (
    <HStack gap={2} vAlign="center">
      <PluginIcon iconUrl={plugin.iconUrl} />
      <VStack gap={0.5}>
        <HStack gap={1.5} vAlign="center" wrap="wrap">
          {onSelect === undefined ? (
            <Text type="body" weight="medium" maxLines={1}>
              {plugin.name}
            </Text>
          ) : (
            <Link onClick={onSelect} type="body" weight="medium" color="primary" maxLines={1}>
              {plugin.name}
            </Link>
          )}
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

/** 插件行属性 */
export interface PluginRowItemProps {
  /** 列表行数据 */
  plugin: PluginRow;
  /** 打开该插件详情 */
  onSelect: () => void;
  /** 行内动作菜单节点 */
  rowActions?: ReactNode;
  /** 是否为当前选中项 */
  isSelected?: boolean;
}

/** 插件行 */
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
          <Text type="body" weight="medium" maxLines={1}>
            {plugin.name}
          </Text>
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
