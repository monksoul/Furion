'use client';

import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { VisuallyHidden } from '@astryxdesign/core/VisuallyHidden';

/** 加载骨架属性。 */
export interface LoadingSectionProps {
  /** 骨架行数，默认 5。 */
  rows?: number;
  /** 紧凑模式，行高更小，默认 false。 */
  compact?: boolean;
}

/**
 * 首屏加载骨架
 *
 * 骨架密度与最终内容一致，并通过状态区向读屏器播报正在加载。
 */
export function LoadingSection({ rows = 5, compact = false }: LoadingSectionProps) {
  const t = useTranslations('common');
  return (
    <VStack gap={2} padding={compact ? 2 : 3} role="status" aria-busy="true">
      <VisuallyHidden>{t('loading')}</VisuallyHidden>
      <Skeleton width="40%" height={20} />
      {Array.from({ length: rows }, (_, index) => (
        <Skeleton key={index} width={index % 3 === 0 ? '92%' : '78%'} height={compact ? 16 : 24} index={index} />
      ))}
    </VStack>
  );
}
