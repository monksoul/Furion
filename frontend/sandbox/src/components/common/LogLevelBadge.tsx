'use client';

import { Token } from '@astryxdesign/core/Token';
import { logLevelBadgeTone, type BadgeTone } from '@/lib/status-tone';

/** 日志级别徽标属性 */
export interface LogLevelBadgeProps {
  /** 后端返回的级别原文，例如 information、warning */
  level: string;
  /** 已翻译的级别文案；省略时直接显示级别原文 */
  label?: string;
}

/** 级别语气到 Token 颜色的映射 */
const TONE_TOKEN_COLOR: Record<BadgeTone, 'red' | 'orange' | 'green' | 'blue' | 'gray'> = {
  error: 'red',
  warning: 'orange',
  success: 'green',
  info: 'blue',
  neutral: 'gray'
};

/** 日志级别徽标，颜色随级别变化 */
export function LogLevelBadge({ level, label }: LogLevelBadgeProps) {
  return (
    <Token
      size="sm"
      color={TONE_TOKEN_COLOR[logLevelBadgeTone(level)]}
      label={label ?? level}
    />
  );
}
