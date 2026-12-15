'use client';

import type { LucideIcon } from 'lucide-react';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';

/** 带数字的顶栏图标按钮属性 */
export interface CountButtonProps {
  /** 动作名称 */
  label: string;
  /** 按钮图标 */
  icon: LucideIcon;
  /** 显示的数量 */
  count: number;
  /** 点击回调 */
  onClick: () => void;
}

/** 顶栏计数按钮 */
export function CountButton({ label, icon, count, onClick }: CountButtonProps) {
  return (
    <IconButton
      label={count > 0 ? label + ' ' + count : label}
      tooltip={count > 0 ? label + ' ' + count : label}
      variant="ghost"
      size="sm"
      icon={
        <HStack gap={1} vAlign="center">
          <Icon icon={icon} size="sm" />
          {count > 0 ? (
            <Text type="label" weight="semibold" hasTabularNumbers>
              {count > 9 ? '9+' : String(count)}
            </Text>
          ) : null}
        </HStack>
      }
      onClick={onClick}
    />
  );
}
