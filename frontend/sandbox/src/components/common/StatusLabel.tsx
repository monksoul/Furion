'use client';

import { HStack } from '@astryxdesign/core/HStack';
import { StatusDot } from '@astryxdesign/core/StatusDot';
import { Text } from '@astryxdesign/core/Text';
import type { DotTone } from '@/lib/status-tone';

/** 状态标签属性。 */
export interface StatusLabelProps {
  /** 状态文案，已按当前语言翻译。 */
  label: string;
  /** 状态点语气。 */
  tone: DotTone;
}

/**
 * 状态点加文字
 *
 * 状态点只表达颜色，含义由文字承担。状态点对读屏器隐藏，
 * 同一状态只播报一次；颜色不能单独承载状态，任何位置都必须带文字。
 */
export function StatusLabel({ label, tone }: StatusLabelProps) {
  return (
    <HStack as="span" gap={1.5} vAlign="center">
      <StatusDot variant={tone} label={label} aria-hidden />
      <Text type="supporting">{label}</Text>
    </HStack>
  );
}
