'use client';

import { Token } from '@astryxdesign/core/Token';
import { logLevelBadgeTone, type BadgeTone } from '@/lib/status-tone';

/** 日志级别徽标属性。 */
export interface LogLevelBadgeProps {
  /** 后端返回的级别原文，例如 information、warning。 */
  level: string;
  /** 已翻译的级别文案；省略时直接显示级别原文。 */
  label?: string;
}

/** 级别语气到 Token 颜色的映射。 */
const TONE_TOKEN_COLOR: Record<BadgeTone, 'red' | 'orange' | 'green' | 'blue' | 'gray'> = {
  error: 'red',
  warning: 'orange',
  success: 'green',
  info: 'blue',
  neutral: 'gray'
};

/**
 * 日志级别徽标
 *
 * 级别属于分类标签而不是行状态；用 Token 表达分类与严重程度，
 * 颜色只由级别决定，计数才用 Badge。
 */
export function LogLevelBadge({ level, label }: LogLevelBadgeProps) {
  return (
    <Token
      size="sm"
      color={TONE_TOKEN_COLOR[logLevelBadgeTone(level)]}
      label={label ?? level}
    />
  );
}
