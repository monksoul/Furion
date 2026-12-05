'use client';

import type { ReactNode } from 'react';
import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 待处理区块的查询状态 */
export interface AttentionSectionState<T> {
  /** 数据 */
  data: T[] | undefined;
  /** 是否首屏加载中 */
  isLoading: boolean;
  /** 是否后台刷新中 */
  isValidating: boolean;
  /** 当前错误 */
  error: unknown;
  /** 重试回调 */
  onRetry: () => void;
}

/** 待处理区块容器属性 */
export interface AttentionSectionCardProps {
  /** 区块标题 */
  title: string;
  /** 标题下的一句话 */
  hint?: string;
  /** 条目数量 */
  count?: number;
  /** 标题右侧动作 */
  action?: ReactNode;
  /** 查询状态 */
  state: AttentionSectionState<unknown>;
  /** 无数据时的占位内容 */
  empty: ReactNode;
  /** 有数据时的内容 */
  children: ReactNode;
}

/** 待处理区块 */
export function AttentionSectionCard({
  title,
  hint,
  count,
  action,
  state,
  empty,
  children,
}: AttentionSectionCardProps) {
  return (
    <VStack gap={3}>
      <HStack justify="between" vAlign="start" wrap="wrap" gap={2}>
        <VStack gap={1}>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Heading level={3} accessibilityLevel={2}>
              {title}
            </Heading>
            {count !== undefined ? <Badge variant="neutral" label={String(count)} /> : null}
          </HStack>
          {hint !== undefined ? (
            <Text type="supporting" color="secondary">
              {hint}
            </Text>
          ) : null}
        </VStack>
        {action}
      </HStack>
      <AsyncSection
        isLoading={state.isLoading}
        isValidating={state.isValidating}
        error={state.error}
        hasData={state.data !== undefined}
        isEmpty={(state.data?.length ?? 0) === 0}
        onRetry={state.onRetry}
        skeleton={<LoadingSection rows={2} compact />}
        empty={empty}
      >
        {children}
      </AsyncSection>
    </VStack>
  );
}
