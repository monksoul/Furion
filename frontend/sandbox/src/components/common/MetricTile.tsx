'use client';

import type { ReactNode } from 'react';
import { Card } from '@astryxdesign/core/Card';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';

/** 指标条目属性 */
export interface MetricTileProps {
  /** 指标名称 */
  label: string;
  /** 主数值 */
  value: ReactNode;
  /** 数值的补充文字 */
  hint?: string;
  /** 右上角图标 */
  icon?: ReactNode;
  /** 点击后跳转的地址 */
  href?: string;
}

/** 单个指标卡片 */
export function MetricTile({ label, value, hint, icon, href }: MetricTileProps) {
  const content = (
    <VStack gap={1.5}>
      <HStack gap={2} vAlign="center" justify="between">
        <Text type="supporting" color="secondary" weight="medium">
          {label}
        </Text>
        {icon}
      </HStack>
      <Text type="display-3" hasTabularNumbers>
        {value}
      </Text>
      {hint !== undefined ? (
        <Text type="supporting" color="secondary">
          {hint}
        </Text>
      ) : null}
    </VStack>
  );

  if (href !== undefined) {
    return (
      <ClickableCard label={label} href={href} padding={3} width="100%">
        {content}
      </ClickableCard>
    );
  }

  return <Card padding={3}>{content}</Card>;
}
