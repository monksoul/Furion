'use client';

import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { safeExternalUrl, safeSitePath } from '@/lib/format';

/** 外部文本属性 */
export interface ExternalTextProps {
  /** 地址或纯文本 */
  value: string | null;
  /** 新标签页提示文案 */
  newTabLabel?: string;
  /** 空值占位符 */
  fallback?: string;
  /** 单行截断行数 */
  maxLines?: number;
}

/** 外部地址文本 */
export function ExternalText({ value, newTabLabel, fallback = '—', maxLines = 1 }: ExternalTextProps) {
  if (value === null || value.length === 0) {
    return (
      <Text type="body" maxLines={maxLines}>
        {fallback}
      </Text>
    );
  }
  const external = safeExternalUrl(value);
  if (external !== null) {
    return (
      <Link href={external} isExternalLink maxLines={maxLines} newTabLabel={newTabLabel}>
        {value}
      </Link>
    );
  }
  const sitePath = safeSitePath(value);
  if (sitePath !== null) {
    return (
      <Link href={sitePath} isExternalLink maxLines={maxLines} newTabLabel={newTabLabel}>
        {value}
      </Link>
    );
  }
  return (
    <Text type="body" maxLines={maxLines}>
      {value}
    </Text>
  );
}
