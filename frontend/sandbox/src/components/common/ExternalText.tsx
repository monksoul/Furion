'use client';

import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { safeExternalUrl } from '@/lib/format';

/** 外部文本属性。 */
export interface ExternalTextProps {
  /** 地址或纯文本；null 时显示占位符。 */
  value: string | null;
  /** 新标签页提示文案；省略时按浏览器默认。 */
  newTabLabel?: string;
  /** 空值占位符，默认破折号。 */
  fallback?: string;
  /** 单行截断行数，默认 1。 */
  maxLines?: number;
}

/**
 * 外部地址文本
 *
 * 绝对 http(s) 地址与站内绝对路径渲染为新标签页链接，其余按纯文本展示。
 * 只接受可安全跳转的地址；任意协议不交给浏览器处理。
 */
export function ExternalText({ value, newTabLabel, fallback = '—', maxLines = 1 }: ExternalTextProps) {
  if (value === null || value.length === 0) {
    return <Text type="body" maxLines={maxLines}>{fallback}</Text>;
  }
  const external = safeExternalUrl(value);
  if (external !== null) {
    return <Link href={external} isExternalLink maxLines={maxLines} newTabLabel={newTabLabel}>{value}</Link>;
  }
  if (value.startsWith('/') && !value.startsWith('//')) {
    return <Link href={value} isExternalLink maxLines={maxLines} newTabLabel={newTabLabel}>{value}</Link>;
  }
  return <Text type="body" maxLines={maxLines}>{value}</Text>;
}
