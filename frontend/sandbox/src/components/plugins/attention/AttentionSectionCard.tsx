'use client';

import type { ReactNode } from 'react';
import { Badge } from '@astryxdesign/core/Badge';
import { Card } from '@astryxdesign/core/Card';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 单个待处理区块的查询状态。 */
export interface AttentionSectionState<T> {
  /** 数据；尚未加载时为 undefined。 */
  data: T[] | undefined;
  /** 是否处于首屏加载。 */
  isLoading: boolean;
  /** 是否在已有数据上后台刷新。 */
  isValidating: boolean;
  /** 当前错误；取消的请求由调用方过滤。 */
  error: unknown;
  /** 重试回调。 */
  onRetry: () => void;
}

/** 待处理区块容器属性。 */
export interface AttentionSectionCardProps {
  /** 区块标题。 */
  title: string;
  /** 标题下的一句话含义，可省略。 */
  hint?: string;
  /** 区块条目数量，显示在标题旁；省略时不显示。 */
  count?: number;
  /** 标题右侧动作，可省略。 */
  action?: ReactNode;
  /** 区块查询状态。 */
  state: AttentionSectionState<unknown>;
  /** 空数据占位，空态与错误态分开。 */
  empty: ReactNode;
  /** 有数据时的正文。 */
  children: ReactNode;
}

/**
 * 待处理区块容器
 *
 * 统一卡片、标题、数量、含义、四态与刷新提示。
 * 空态内容是正向文案，加载失败走可重试的错误态，两者不会混在一起。
 */
export function AttentionSectionCard({ title, hint, count, action, state, empty, children }: AttentionSectionCardProps) {
  return (
    <Card padding={5}>
      <VStack gap={3}>
        <HStack justify="between" vAlign="start" wrap="wrap" gap={2}>
          <VStack gap={1}>
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Heading level={2}>{title}</Heading>
              {count !== undefined ? <Badge variant="neutral" label={String(count)} /> : null}
            </HStack>
            {hint !== undefined ? <Text type="supporting" color="secondary">{hint}</Text> : null}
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
    </Card>
  );
}
