'use client';

import type { ReactNode } from 'react';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';

/** 指标条目属性 */
export interface MetricTileProps {
  /** 指标名称 */
  label: string;
  /** 主数值，已按当前语言格式化 */
  value: ReactNode;
  /** 数值的补充文字，例如单位或判定依据 */
  hint?: string;
  /** 右上角图标 */
  icon?: ReactNode;
}

/** 单个指标卡片，显示名称、数值和补充文字 */
export function MetricTile({ label, value, hint, icon }: MetricTileProps) {
  return (
    <Card padding={4}>
      <VStack gap={2}>
        <HStack gap={2} vAlign="center" justify="between">
          <Text type="supporting" weight="medium">{label}</Text>
          {icon}
        </HStack>
        <Text type="display-3" hasTabularNumbers>{value}</Text>
        {hint !== undefined ? <Text type="supporting" color="secondary">{hint}</Text> : null}
      </VStack>
    </Card>
  );
}
