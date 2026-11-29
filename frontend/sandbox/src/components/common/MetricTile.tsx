'use client';

import type { ReactNode } from 'react';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';

/** 指标条目属性。 */
export interface MetricTileProps {
  /** 指标名称，一句话说明这格是什么。 */
  label: string;
  /** 主数值，已按当前语言格式化。 */
  value: ReactNode;
  /** 数值的补充说明，例如单位来源或判定依据。 */
  hint?: string;
  /** 右上角图标，只做视觉提示，不承载含义。 */
  icon?: ReactNode;
}

/**
 * 单个指标条目
 *
 * 全站指标共用这一种排版：标签、大号数值、补充说明。数值使用等宽数字，
 * 多个指标并排时数位对齐。
 */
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
